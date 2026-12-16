using System.Net;
using System.Net.Sockets;
using System.Text;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Infrastructure.Sending;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.Communication;

/// <summary>
/// B13 – phân loại kết quả SMTP (AC14, SQ08): 4xx / không kết nối được → lỗi tạm thời; 5xx người nhận → lỗi hẳn; mất kết nối sau khi gửi nội dung → Unknown
/// (có thể máy chủ đã nhận – đối soát, không tự gửi lại); thư không dựng được → lỗi hẳn; chưa cấu hình → lỗi tạm thời. Máy chủ SMTP giả trên localhost.
/// </summary>
public sealed class SmtpClassificationTests
{
    private static EmailEnvelope Envelope(string to = "nv01@nah.vn") => new(Guid.NewGuid(), to, "Tiêu đề", "<p>Nội dung</p>", []);

    private static SmtpEmailSender Sender(int port, string from = "ems@nah.vn") => new(Options.Create(new SmtpOptions
    {
        Host = "127.0.0.1", Port = port, EnableSsl = false, FromAddress = from, TimeoutSeconds = 10,
    }), NullLogger<SmtpEmailSender>.Instance);

    /// <summary>Máy chủ SMTP tối giản: trả <paramref name="rcptReply"/> cho RCPT TO; <paramref name="dropAfterData"/> = đóng kết nối sau khi nhận nội dung.</summary>
    private static (int Port, Task Server) FakeServer(string rcptReply, bool dropAfterData = false)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
                await writer.WriteLineAsync("220 fake ESMTP");
                while (await reader.ReadLineAsync() is { } line)
                {
                    var command = line.ToUpperInvariant();
                    if (command.StartsWith("EHLO") || command.StartsWith("HELO")) await writer.WriteLineAsync("250 fake");
                    else if (command.StartsWith("MAIL FROM")) await writer.WriteLineAsync("250 OK");
                    else if (command.StartsWith("RCPT TO")) await writer.WriteLineAsync(rcptReply);
                    else if (command.StartsWith("DATA"))
                    {
                        await writer.WriteLineAsync("354 go ahead");
                        while (await reader.ReadLineAsync() is { } data && data != ".") { }
                        if (dropAfterData) return; // mất phản hồi sau khi máy chủ đã nhận nội dung
                        await writer.WriteLineAsync("250 queued");
                    }
                    else if (command.StartsWith("QUIT"))
                    {
                        await writer.WriteLineAsync("221 bye");
                        return;
                    }
                    else if (command.StartsWith("RSET")) await writer.WriteLineAsync("250 OK");
                    else await writer.WriteLineAsync("250 OK");
                }
            }
            catch (IOException) { }
            finally
            {
                listener.Stop();
            }
        });
        return (port, server);
    }

    [Fact]
    public async Task Accepted_mail_returns_accepted_with_ems_message_id()
    {
        var (port, server) = FakeServer("250 OK");
        var envelope = Envelope();
        var result = await Sender(port).SendAsync(envelope, CancellationToken.None);
        await server;
        Assert.Equal(EmailSendOutcome.Accepted, result.Outcome);
        Assert.Equal($"<{envelope.MessageId:N}@ems>", result.ProviderMessageId);
    }

    [Fact]
    public async Task Recipient_rejected_with_5xx_is_permanent_failure()
    {
        var (port, server) = FakeServer("550 mailbox unavailable");
        var result = await Sender(port).SendAsync(Envelope(), CancellationToken.None);
        await server;
        Assert.Equal((EmailSendOutcome.PermanentFailure, "550"), (result.Outcome, result.ResponseCode));
    }

    [Fact]
    public async Task Server_busy_4xx_is_transient_failure()
    {
        var (port, server) = FakeServer("451 try again later");
        var result = await Sender(port).SendAsync(Envelope(), CancellationToken.None);
        await server;
        Assert.Equal(EmailSendOutcome.TransientFailure, result.Outcome);
    }

    [Fact]
    public async Task Connection_lost_after_data_is_unknown_not_failure()
    {
        var (port, server) = FakeServer("250 OK", dropAfterData: true);
        var result = await Sender(port).SendAsync(Envelope(), CancellationToken.None);
        await server;
        Assert.Equal(EmailSendOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public async Task Connection_refused_is_transient_failure()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop(); // cổng không còn ai nghe

        var result = await Sender(port).SendAsync(Envelope(), CancellationToken.None);

        Assert.Equal((EmailSendOutcome.TransientFailure, "CONNECT"), (result.Outcome, result.ResponseCode));
    }

    [Fact]
    public async Task Unbuildable_message_is_permanent_failure_and_missing_configuration_is_transient()
    {
        var invalid = await Sender(25).SendAsync(Envelope("khong-phai-dia-chi"), CancellationToken.None);
        Assert.Equal((EmailSendOutcome.PermanentFailure, "INVALID_MESSAGE"), (invalid.Outcome, invalid.ResponseCode));

        var notConfigured = await new SmtpEmailSender(Options.Create(new SmtpOptions()), NullLogger<SmtpEmailSender>.Instance)
            .SendAsync(Envelope(), CancellationToken.None);
        Assert.Equal((EmailSendOutcome.TransientFailure, "NOT_CONFIGURED"), (notConfigured.Outcome, notConfigured.ResponseCode));
    }
}
