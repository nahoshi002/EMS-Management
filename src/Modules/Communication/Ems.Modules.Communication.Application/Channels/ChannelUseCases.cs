using System.Text.Json;
using System.Text.RegularExpressions;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Application.Channels;

// Kênh SMS / Zalo OA (chốt 2026-11-14): khung kênh chung như email (hàng đợi, lần thử, kết quả nhà cung cấp); nhà cung cấp SMS theo HTTP cấu hình,
// chế độ giả lập ghi tệp để thử; Zalo OA tắt tới khi có OA và khóa truy cập.

/// <summary>Cấu hình mục "Channels".</summary>
public sealed class ChannelOptions
{
    public const string SectionName = "Channels";

    public int MaxAttempts { get; set; } = 3;

    public ChannelProviderOptions Sms { get; set; } = new();

    public ChannelProviderOptions Zalo { get; set; } = new();

    /// <summary>Zalo và Zalo_Template (tin mẫu ZBS) dùng chung cấu hình ứng dụng/OA Zalo.</summary>
    public ChannelProviderOptions For(ChannelMessageChannel channel) => channel == ChannelMessageChannel.Sms ? Sms : Zalo;
}

/// <summary>
/// <see cref="Mode"/>: Disabled (mặc định), File (ghi tệp vào <see cref="FileDirectory"/> – thử nghiệm), Http (gọi nhà cung cấp).
/// SMS Http: POST <see cref="Url"/>, thân <see cref="BodyTemplate"/> với {phone}, {message}, {brandname} (đã thoát JSON), header xác thực tùy chọn.
/// Zalo Http: API OA v3 gửi tin tư vấn (<see cref="Url"/> mặc định https://openapi.zalo.me/v3.0/oa/message/cs) với header access_token.
/// Khóa/mật khẩu đặt qua biến môi trường, không đưa vào repo.
/// </summary>
public sealed class ChannelProviderOptions
{
    public string Mode { get; set; } = "Disabled";
    public string? FileDirectory { get; set; }
    public string? Url { get; set; }
    public string? AuthHeader { get; set; }
    public string? AuthValue { get; set; }
    public string? BodyTemplate { get; set; }
    public string? Brandname { get; set; }
    /// <summary>Zalo: access token cố định (cách cũ – hết hạn sau 25 giờ). Chỉ dùng khi chưa kết nối OA trên màn hình EMS.</summary>
    public string? AccessToken { get; set; }

    /// <summary>Zalo: App ID của ứng dụng trên developers.zalo.me (dùng để làm mới token).</summary>
    public string? AppId { get; set; }

    /// <summary>Zalo: khóa bí mật của ứng dụng (header secret_key khi làm mới token; cũng là gốc khóa mã hóa token lưu CSDL). Chỉ qua biến môi trường.</summary>
    public string? SecretKey { get; set; }

    /// <summary>Zalo: địa chỉ làm mới token, mặc định https://oauth.zaloapp.com/v4/oa/access_token.</summary>
    public string? OAuthUrl { get; set; }

    /// <summary>Zalo: địa chỉ gửi tin mẫu ZBS qua số điện thoại, mặc định https://business.openapi.zalo.me/message/template.</summary>
    public string? TemplateUrl { get; set; }

    /// <summary>Zalo: gốc API quản lý mẫu ZBS (lấy danh sách/chi tiết mẫu), mặc định https://business.openapi.zalo.me.</summary>
    public string? BusinessApiUrl { get; set; }

    /// <summary>
    /// Zalo: "OA Secret Key" ở trang cài đặt Webhook của ứng dụng – kiểm chữ ký X-ZEvent-Signature (mac = sha256(appId + data + timeStamp + OAsecretKey)).
    /// Trống = không nhận webhook (trả 401). Chỉ qua biến môi trường.
    /// </summary>
    public string? WebhookSecretKey { get; set; }

    /// <summary>Zalo: ảnh (https) hiển thị trên mẫu "yêu cầu chia sẻ thông tin" gửi người quan tâm OA (Zalo bắt buộc có ảnh).</summary>
    public string? InfoRequestImageUrl { get; set; }

    public bool Enabled => !string.Equals(Mode, "Disabled", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Kết quả một lần gửi qua nhà cung cấp; <paramref name="Permanent"/> = lỗi không thử lại (vd số sai). <paramref name="FallbackEligible"/> = tin Tư vấn
/// Zalo không gửi được vì người nhận không tương tác/không quan tâm OA → có thể chuyển sang mẫu ZBS dự phòng.
/// </summary>
public sealed record ChannelSendResult(bool Success, string? ProviderMessageId, string? Error, bool Permanent = false, bool FallbackEligible = false);

/// <summary>Nhà cung cấp của một kênh theo chế độ cấu hình (Infrastructure cài đặt File/Http).</summary>
public interface IChannelProvider
{
    ChannelMessageChannel Channel { get; }

    string Mode { get; }

    Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken);
}

[RequirePermission(CommunicationPermissions.ChannelMessageRead)]
public sealed record ListChannelMessagesQuery(ChannelMessageChannel? Channel, ChannelMessageStatus? Status) : IQuery<IReadOnlyList<ChannelMessageDto>>;

[RequirePermission(CommunicationPermissions.ChannelMessageManage)]
public sealed record RetryChannelMessageCommand(Guid Id, byte[] RowVersion) : ICommand<ChannelMessageDto>;

internal sealed class ChannelHandlers(ICommunicationDbContext db, TimeProvider clock) :
    IQueryHandler<ListChannelMessagesQuery, IReadOnlyList<ChannelMessageDto>>,
    ICommandHandler<RetryChannelMessageCommand, ChannelMessageDto>
{
    public async Task<Result<IReadOnlyList<ChannelMessageDto>>> Handle(ListChannelMessagesQuery query, CancellationToken cancellationToken) =>
        await db.ChannelMessages.AsNoTracking().Where(m => query.Channel == null || m.Channel == query.Channel)
            .Where(m => query.Status == null || m.Status == query.Status)
            .OrderByDescending(m => m.CreatedAt).Take(500).Select(ChannelMessageMappings.Projection).ToListAsync(cancellationToken);

    public async Task<Result<ChannelMessageDto>> Handle(RetryChannelMessageCommand command, CancellationToken cancellationToken)
    {
        var message = await db.ChannelMessages.FirstOrDefaultAsync(m => m.Id == command.Id, cancellationToken);
        if (message is null) return CommonErrors.NotFound(nameof(ChannelMessage));
        var version = db.CheckAndTrackVersion(message, command.RowVersion);
        if (version.IsFailure) return version.Error;
        message.Retry(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return message.ToDto();
    }
}

/// <summary>Xếp hàng tin SMS/Zalo (chuẩn hóa số điện thoại VN về dạng 84…).</summary>
internal sealed partial class ChannelMessageSender(ICommunicationDbContext db, ICurrentUser currentUser, IOptions<ChannelOptions> options, TimeProvider clock)
    : IChannelMessageSender
{
    public bool IsEnabled(string channel) =>
        Enum.TryParse<ChannelMessageChannel>(channel, true, out var c) && options.Value.For(c).Enabled;

    public async Task<Result<Guid>> QueueAsync(ChannelMessageRequest request, CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<ChannelMessageChannel>(request.Channel, true, out var channel)) return CommunicationErrors.ChannelAddressInvalid;
        if (!options.Value.For(channel).Enabled) return CommunicationErrors.ChannelDisabled(channel.ToString());
        var address = Normalize(channel, request.Address);
        if (address is null) return CommunicationErrors.ChannelAddressInvalid;
        if (channel == ChannelMessageChannel.Zalo_Template)
        {
            if (request.ZaloTemplateId is not { } templateId) return CommunicationErrors.ZaloTemplateRequired;
            var template = await db.ZaloTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == templateId, cancellationToken);
            if (template is null || !template.IsUsable) return CommunicationErrors.ZaloTemplateNotUsable;
        }
        var body = request.Body.Trim();
        var message = ChannelMessage.Create(currentUser.CompanyId, channel, address, request.ContactId, body.Length == 0 ? "(tin mẫu ZBS)" : body,
                request.SourceType, request.SourceId, clock.GetUtcNow())
            .WithTemplate(channel == ChannelMessageChannel.Zalo_Template ? request.ZaloTemplateId : null,
                request.Variables is { Count: > 0 } v ? JsonSerializer.Serialize(v) : null,
                channel == ChannelMessageChannel.Zalo ? Normalize(ChannelMessageChannel.Sms, request.FallbackPhone) : null);
        db.ChannelMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);
        return message.Id;
    }

    public async Task<IReadOnlyList<ChannelMessageInfo>> GetForContactsAsync(IReadOnlyCollection<Guid> contactIds, CancellationToken cancellationToken = default)
    {
        var ids = contactIds.Distinct().ToList();
        return await db.ChannelMessages.AsNoTracking().Where(m => m.ContactId != null && ids.Contains(m.ContactId.Value))
            .OrderByDescending(m => m.CreatedAt).Take(500)
            .Select(m => new ChannelMessageInfo(m.Id, m.Channel.ToString(), m.Address, m.Body, m.Status.ToString(), m.ContactId, m.SourceType, m.CreatedAt,
                m.SentAt, m.LastError))
            .ToListAsync(cancellationToken);
    }

    /// <summary>SMS: số Việt Nam 0xxxxxxxxx / +84 / 84 (9–10 chữ số sau mã vùng) → 84xxxxxxxxx. Zalo: user id chữ số.</summary>
    public static string? Normalize(ChannelMessageChannel channel, string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        var text = address.Trim();
        if (channel == ChannelMessageChannel.Zalo) return ZaloId().IsMatch(text) ? text : null;
        // Sms và Zalo_Template (tin mẫu ZBS gửi qua số điện thoại gắn Zalo – định dạng 84…).
        var digits = new string(text.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("84")) digits = digits[2..];
        else if (digits.StartsWith('0')) digits = digits[1..];
        return digits.Length is 9 or 10 ? "84" + digits : null;
    }

    [GeneratedRegex("^[0-9]{5,40}$")]
    private static partial Regex ZaloId();
}

/// <summary>Worker: gửi tin đến hạn qua nhà cung cấp theo chế độ cấu hình; ghi kết quả từng lần (chạy theo từng công ty).</summary>
public sealed class ChannelDispatcher(ICommunicationDbContext db, IEnumerable<IChannelProvider> providers, IOptions<ChannelOptions> options,
    TimeProvider clock, ILogger<ChannelDispatcher> logger)
{
    public async Task<int> RunAsync(int batchSize, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.ChannelMessages.Where(m => m.Status == ChannelMessageStatus.Queued && (m.NextAttemptAt == null || m.NextAttemptAt <= now))
            .OrderBy(m => m.NextAttemptAt).Take(batchSize).ToListAsync(cancellationToken);
        foreach (var message in due)
        {
            var settings = options.Value.For(message.Channel);
            var provider = providers.FirstOrDefault(p => p.Channel == message.Channel && string.Equals(p.Mode, settings.Mode, StringComparison.OrdinalIgnoreCase));
            if (provider is null)
            {
                message.AttemptFailed($"Kênh {message.Channel} chưa cấu hình nhà cung cấp (Mode={settings.Mode}).", now, options.Value.MaxAttempts, permanent: false);
                await db.SaveChangesAsync(CancellationToken.None);
                continue;
            }
            try
            {
                var result = await provider.SendAsync(message, settings, cancellationToken);
                if (result.Success) message.Sent(result.ProviderMessageId, clock.GetUtcNow());
                else if (result.FallbackEligible && await FallbackAsync(message, result, cancellationToken)) { }
                else message.AttemptFailed(result.Error ?? "Nhà cung cấp từ chối.", clock.GetUtcNow(), options.Value.MaxAttempts, result.Permanent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Gửi tin {Channel} {MessageId} lỗi.", message.Channel, message.Id);
                message.AttemptFailed(ex.Message, clock.GetUtcNow(), options.Value.MaxAttempts, permanent: false);
            }
            // Lưu ngay sau mỗi tin (sửa lỗi 2026-11-29): trước đây chỉ lưu sau cả lô – dừng/hủy giữa lô thì tin đã gửi vẫn là Queued và bị GỬI LẠI.
            // Không truyền token hủy: tin đã gửi ra ngoài phải được ghi nhận.
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return due.Count;
    }

    /// <summary>
    /// Tin Tư vấn Zalo không tới được người nhận (không tương tác 7 ngày / chưa quan tâm OA) và công ty đã đặt mẫu ZBS dự phòng (2026-11-23): đóng tin gốc
    /// (Failed, ghi rõ đã chuyển) và xếp hàng tin mẫu ZBS tới số điện thoại của người nhận. Không có số hoặc mẫu dự phòng → xử lý lỗi như thường.
    /// </summary>
    private async Task<bool> FallbackAsync(ChannelMessage message, ChannelSendResult result, CancellationToken cancellationToken)
    {
        if (message.Channel != ChannelMessageChannel.Zalo || message.FallbackAddress is not { } phone) return false;
        var template = (await db.ZaloTemplates.AsNoTracking().Where(t => t.IsFallback && t.Status == ZaloTemplateStatus.Active).ToListAsync(cancellationToken))
            .FirstOrDefault(t => t.IsUsable);
        if (template is null) return false;
        var now = clock.GetUtcNow();
        var copy = ChannelMessage.Create(message.CompanyId, ChannelMessageChannel.Zalo_Template, phone, message.ContactId, message.Body, message.SourceType,
            message.SourceId, now).WithTemplate(template.Id, message.Variables, null, message.Id);
        db.ChannelMessages.Add(copy);
        message.AttemptFailed($"{result.Error} → đã chuyển sang tin mẫu ZBS \"{template.Name}\" tới {phone}.", now, options.Value.MaxAttempts, permanent: true);
        logger.LogInformation("Tin Zalo {MessageId} chuyển sang mẫu ZBS {Template}.", message.Id, template.ZaloId);
        return true;
    }
}
