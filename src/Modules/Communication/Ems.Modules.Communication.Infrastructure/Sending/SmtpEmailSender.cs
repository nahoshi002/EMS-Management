using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Application.Sending;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Infrastructure.Sending;

/// <summary>
/// Cấu hình SMTP (D09, NV-04 – chốt 2026-11-11: SMTP qua System.Net.Mail, không thêm gói NuGet). Mật khẩu chỉ đặt qua user-secrets/biến môi trường
/// (<c>Email__Smtp__Password</c>), không để trong repo (NFR-SEC-003). Dev: <see cref="PickupDirectory"/> ghi tệp .eml thay vì gửi thật.
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Email:Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = string.Empty;
    public string? FromName { get; set; }
    public string? PickupDirectory { get; set; }
    public int TimeoutSeconds { get; set; } = 30;
}

/// <summary>
/// Gửi qua SMTP. Phân loại kết quả (AC14): mã 4xx, không kết nối được → lỗi tạm thời; 5xx người nhận/hộp thư → lỗi hẳn;
/// timeout, đứt kết nối khi đang truyền và lỗi không phân loại → <c>Unknown</c> (có thể máy chủ đã nhận – đối soát, không tự gửi lại).
/// Message-ID = mã thư EMS để đối soát với nhà cung cấp.
/// </summary>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task<EmailSendResult> SendAsync(EmailEnvelope envelope, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.FromAddress) || (string.IsNullOrWhiteSpace(settings.Host) && string.IsNullOrWhiteSpace(settings.PickupDirectory)))
            return new EmailSendResult(EmailSendOutcome.TransientFailure, null, "NOT_CONFIGURED", "Chưa cấu hình máy chủ gửi thư (Email:Smtp).");

        var messageId = $"<{envelope.MessageId:N}@ems>";
        using var mail = new MailMessage();
        try
        {
            // Thư không dựng được (địa chỉ sai, tiêu đề có xuống dòng…) chưa hề gửi đi: lỗi hẳn, không phải Unknown (AC14).
            mail.From = new MailAddress(settings.FromAddress, settings.FromName);
            mail.Subject = envelope.Subject;
            mail.Body = envelope.HtmlBody;
            mail.IsBodyHtml = true;
            mail.To.Add(envelope.To);
            mail.Headers.Add("Message-ID", messageId);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return new EmailSendResult(EmailSendOutcome.PermanentFailure, null, "INVALID_MESSAGE", ex.Message);
        }
        var streams = new List<MemoryStream>();
        try
        {
            foreach (var file in envelope.Attachments)
            {
                var stream = new MemoryStream(file.Content, writable: false);
                streams.Add(stream);
                mail.Attachments.Add(new Attachment(stream, file.FileName, file.MimeType));
            }

            using var client = new SmtpClient();
            client.Timeout = settings.TimeoutSeconds * 1000;
            if (!string.IsNullOrWhiteSpace(settings.PickupDirectory))
            {
                Directory.CreateDirectory(settings.PickupDirectory);
                client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
                client.PickupDirectoryLocation = Path.GetFullPath(settings.PickupDirectory);
            }
            else
            {
                client.Host = settings.Host!;
                client.Port = settings.Port;
                client.EnableSsl = settings.EnableSsl;
                if (!string.IsNullOrEmpty(settings.UserName)) client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
            }

            await client.SendMailAsync(mail, cancellationToken);
            return new EmailSendResult(EmailSendOutcome.Accepted, messageId, "250");
        }
        catch (SmtpFailedRecipientException ex) when (IsPermanent(ex.StatusCode))
        {
            return new EmailSendResult(EmailSendOutcome.PermanentFailure, null, ((int)ex.StatusCode).ToString(), "Người nhận bị máy chủ từ chối.");
        }
        catch (SmtpException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.HostNotFound
                                           or SocketError.HostUnreachable or SocketError.NetworkUnreachable })
        {
            return new EmailSendResult(EmailSendOutcome.TransientFailure, null, "CONNECT", "Không kết nối được máy chủ gửi thư.");
        }
        catch (SmtpException ex) when (IsTransient(ex.StatusCode))
        {
            return new EmailSendResult(EmailSendOutcome.TransientFailure, null, ((int)ex.StatusCode).ToString(), "Máy chủ gửi thư báo lỗi tạm thời.");
        }
        catch (SmtpException ex) when (IsPermanent(ex.StatusCode))
        {
            return new EmailSendResult(EmailSendOutcome.PermanentFailure, null, ((int)ex.StatusCode).ToString(), "Máy chủ gửi thư từ chối thư.");
        }
        catch (Exception ex) when (ex is SmtpException or IOException or TimeoutException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // SQ08 "Mất phản hồi kết quả chưa rõ": không đoán, ghi Unknown và giữ căn cứ.
            logger.LogWarning(ex, "Gửi thư {MessageId} không rõ kết quả.", envelope.MessageId);
            return new EmailSendResult(EmailSendOutcome.Unknown, messageId, ex is SmtpException smtp ? ((int)smtp.StatusCode).ToString() : null, ex.GetType().Name);
        }
        finally
        {
            foreach (var stream in streams) await stream.DisposeAsync();
        }
    }

    private static bool IsTransient(SmtpStatusCode code) => (int)code is >= 400 and < 500;

    private static bool IsPermanent(SmtpStatusCode code) => (int)code is >= 500 and < 600 && code != SmtpStatusCode.GeneralFailure;
}

/// <summary>
/// Worker: thư tới người liên hệ CRM đã được nhà cung cấp nhận → chuyển cho phân hệ đăng ký <see cref="IContactEmailListener"/> (CRM ghi tương tác
/// Email vào đúng hồ sơ khách hàng – FR-CRM-006). Bên nhận idempotent theo thư; lỗi → Outbox thử lại.
/// </summary>
public sealed class EmailContactMessageAcceptedHandler(IEnumerable<IContactEmailListener> listeners) : IOutboxMessageHandler
{
    public string EventType => nameof(EmailContactMessageAccepted);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<EmailContactMessageAccepted>();
        if (data is null) return OutboxHandleResult.Failed;
        foreach (var listener in listeners)
            await listener.OnAcceptedAsync(new ContactEmailAccepted(data.MessageId, data.ContactId, data.Subject, data.AcceptedAt), cancellationToken);
        return OutboxHandleResult.Done;
    }
}

/// <summary>Worker: nhận việc <c>EmailMessageQueued</c> (lease, thử lại – OutboxProcessor) và gửi một thư.</summary>
public sealed class EmailMessageQueuedHandler(EmailDispatcher dispatcher) : IOutboxMessageHandler
{
    private sealed record Payload(Guid MessageId, int Sequence);

    public string EventType => "EmailMessageQueued";

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<Payload>();
        if (data is null) return OutboxHandleResult.Failed;
        return await dispatcher.SendAsync(data.MessageId, cancellationToken) switch
        {
            DispatchOutcome.Done => OutboxHandleResult.Done,
            DispatchOutcome.Retry => OutboxHandleResult.Retry,
            DispatchOutcome.Failed => OutboxHandleResult.Failed,
            _ => OutboxHandleResult.NeedsReconciliation,
        };
    }

    /// <summary>A7: hết cửa sổ thử lại → thư Failed (hoặc Unknown nếu đang gửi dở) để đợt gửi kết thúc được; không gửi lại.</summary>
    public async Task OnRetryExhaustedAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        if (message.ReadData<Payload>() is { } data) await dispatcher.GiveUpAsync(data.MessageId, cancellationToken);
    }
}
