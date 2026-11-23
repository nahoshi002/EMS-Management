using System.Globalization;
using System.Text.Json;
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

// Zalo – mẫu ZBS Template Message, người quan tâm OA, webhook (tài liệu developers.zalo.me đối chiếu 2026-11-23; quyết định chủ dự án 2026-11-23):
// - Mẫu ZBS: GET business.openapi.zalo.me/template/all (offset, limit ≤ 100) và /template/info/v2?template_id= (listParams, templateTag, price_sdt).
// - Gửi mẫu qua SĐT: POST business.openapi.zalo.me/message/template { phone, template_id, template_data, tracking_id } – tính phí theo tin.
// - Webhook: follow/unfollow, user_send_*, user_submit_info; chữ ký X-ZEvent-Signature: mac = sha256(appId + data + timeStamp + OAsecretKey).
// - Mẫu tin Tư vấn "request_user_info": người dùng điền tên, số điện thoại… → sự kiện user_submit_info.

/// <summary>Zalo trả lỗi (error ≠ 0) hoặc không gọi được. <paramref name="Code"/> = mã lỗi Zalo (0 khi lỗi mạng/HTTP).</summary>
public sealed class ZaloApiException(int code, string message, bool transient) : Exception(message)
{
    public int Code { get; } = code;

    public bool Transient { get; } = transient;

    /// <summary>Token hỏng/hết hạn: OA API -216/-220, ZBS -124.</summary>
    public bool TokenRejected => Code is -216 or -220 or -124;
}

public sealed record ZaloTemplateSummary(string Id, string Name, string? Status);

public sealed record ZaloTemplateDetail(string Id, string Name, string? Status, string? Tag, decimal? Price, IReadOnlyList<ZaloTemplateParam> Params,
    string? PreviewUrl);

/// <summary>Gọi Zalo OpenAPI / ZBS (Infrastructure). Lỗi → <see cref="ZaloApiException"/>.</summary>
public interface IZaloOpenApi
{
    Task<IReadOnlyList<ZaloTemplateSummary>> ListTemplatesAsync(string accessToken, CancellationToken cancellationToken);

    Task<ZaloTemplateDetail> GetTemplateAsync(string accessToken, string templateId, CancellationToken cancellationToken);

    Task RequestUserInfoAsync(string accessToken, string userId, string title, string subtitle, string imageUrl, CancellationToken cancellationToken);
}

public sealed record ZaloTemplateViewDto(Guid Id, string ZaloId, string Name, string? ZaloStatus, string? Tag, decimal? Price,
    IReadOnlyList<ZaloTemplateParam> Params, IReadOnlyDictionary<string, string> Mapping, string? PreviewUrl, bool IsFallback, bool Usable, string Status,
    DateTimeOffset? LastSyncedAt, string RowVersion) : Ems.SharedKernel.Contracts.IVersionedDto;

/// <summary>Lấy danh sách mẫu đã đồng bộ (cả cách điền tham số).</summary>
[RequirePermission(CommunicationPermissions.ChannelMessageRead)]
public sealed record ListZaloTemplatesQuery : IQuery<IReadOnlyList<ZaloTemplateViewDto>>;

/// <summary>Đồng bộ mẫu ZBS từ Zalo (mọi trạng thái; mẫu không còn → Removed). Giữ cách điền tham số đã đặt.</summary>
[RequirePermission(CommunicationPermissions.ZaloOaManage)]
public sealed record SyncZaloTemplatesCommand : ICommand<IReadOnlyList<ZaloTemplateViewDto>>;

/// <summary>Đặt cách điền tham số (tên tham số → nội dung có biến) và mẫu dự phòng (chỉ một mẫu dự phòng mỗi công ty).</summary>
[RequirePermission(CommunicationPermissions.ZaloOaManage)]
public sealed record ConfigureZaloTemplateCommand(Guid Id, byte[] RowVersion, IReadOnlyDictionary<string, string> Mapping, bool IsFallback)
    : ICommand<ZaloTemplateViewDto>;

internal sealed class ZaloTemplateHandlers(ICommunicationDbContext db, ICurrentUser currentUser, ZaloTokenProvider tokens, IZaloOpenApi zalo, TimeProvider clock) :
    IQueryHandler<ListZaloTemplatesQuery, IReadOnlyList<ZaloTemplateViewDto>>,
    ICommandHandler<SyncZaloTemplatesCommand, IReadOnlyList<ZaloTemplateViewDto>>,
    ICommandHandler<ConfigureZaloTemplateCommand, ZaloTemplateViewDto>
{
    public async Task<Result<IReadOnlyList<ZaloTemplateViewDto>>> Handle(ListZaloTemplatesQuery query, CancellationToken cancellationToken) =>
        (await db.ZaloTemplates.AsNoTracking().OrderBy(t => t.Status).ThenBy(t => t.Name).ToListAsync(cancellationToken)).Select(View).ToList();

    public async Task<Result<IReadOnlyList<ZaloTemplateViewDto>>> Handle(SyncZaloTemplatesCommand command, CancellationToken cancellationToken)
    {
        // Gọi Zalo trước (ngoài mọi transaction – quy tắc 8), rồi mới ghi CSDL một lần.
        var fetched = await tokens.CallAsync(async token =>
        {
            var list = await zalo.ListTemplatesAsync(token, cancellationToken);
            var details = new List<ZaloTemplateDetail>();
            foreach (var t in list) details.Add(await zalo.GetTemplateAsync(token, t.Id, cancellationToken));
            return details;
        }, cancellationToken);
        if (fetched.IsFailure) return fetched.Error;

        var now = clock.GetUtcNow();
        var existing = await db.ZaloTemplates.ToListAsync(cancellationToken);
        foreach (var detail in fetched.Value)
        {
            var row = existing.FirstOrDefault(t => t.ZaloId == detail.Id);
            if (row is null)
            {
                db.ZaloTemplates.Add(row = ZaloTemplate.Create(currentUser.CompanyId, detail.Id));
                existing.Add(row);
            }
            row.Synced(detail.Name, detail.Status, detail.Tag, detail.Price, detail.Params, detail.PreviewUrl, now);
        }
        var seen = fetched.Value.Select(d => d.Id).ToHashSet();
        foreach (var gone in existing.Where(t => !seen.Contains(t.ZaloId) && t.Status == ZaloTemplateStatus.Active)) gone.Removed(now);
        db.RecordAccess("Zalo_Template", null, "Sync", new { count = fetched.Value.Count });
        await db.SaveChangesAsync(cancellationToken);
        return existing.OrderBy(t => t.Status).ThenBy(t => t.Name).Select(View).ToList();
    }

    public async Task<Result<ZaloTemplateViewDto>> Handle(ConfigureZaloTemplateCommand command, CancellationToken cancellationToken)
    {
        var template = await db.ZaloTemplates.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (template is null) return CommonErrors.NotFound(nameof(ZaloTemplate));
        var version = db.CheckAndTrackVersion(template, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.IsFallback)
            foreach (var other in await db.ZaloTemplates.Where(t => t.IsFallback && t.Id != template.Id).ToListAsync(cancellationToken)) other.ClearFallback();
        template.Configure(command.Mapping, command.IsFallback);
        db.RecordAccess("Zalo_Template", template.Id, "Configure", new { command.IsFallback });
        await db.SaveChangesAsync(cancellationToken);
        return View(template);
    }

    internal static ZaloTemplateViewDto View(ZaloTemplate t) => new(t.Id, t.ZaloId, t.Name, t.ZaloStatus, t.Tag, t.Price, t.GetParameters(), t.GetMapping(), t.PreviewUrl,
        t.IsFallback, t.IsUsable, t.Status.ToString(), t.LastSyncedAt, Convert.ToBase64String(t.RowVersion));
}

/// <summary>Cài đặt <see cref="IZaloOaDirectory"/> cho CRM.</summary>
internal sealed class ZaloOaDirectory(ICommunicationDbContext db, ZaloTokenProvider tokens, IZaloOpenApi zalo, IOptions<ChannelOptions> options,
    ILogger<ZaloOaDirectory> logger) : IZaloOaDirectory
{
    public const string InfoRequestTitle = "Chia sẻ thông tin với bệnh viện";
    public const string InfoRequestSubtitle = "Vui lòng chia sẻ họ tên và số điện thoại để bệnh viện gửi thông tin chăm sóc, nhắc lịch cho bạn qua Zalo.";

    public Task<IReadOnlyList<ZaloTemplateOption>> ListTemplatesAsync(CancellationToken cancellationToken = default) => OptionsAsync(db, cancellationToken);

    internal static async Task<IReadOnlyList<ZaloTemplateOption>> OptionsAsync(ICommunicationDbContext db, CancellationToken cancellationToken) =>
        (await db.ZaloTemplates.AsNoTracking().Where(t => t.Status == ZaloTemplateStatus.Active).OrderBy(t => t.Name).ToListAsync(cancellationToken))
        .Select(t => new ZaloTemplateOption(t.Id, t.ZaloId, t.Name, t.IsUsable, t.Price, t.Tag,
            t.GetMapping().Values.Any(v => v.Contains("{{Message}}", StringComparison.Ordinal))))
        .ToList();

    public async Task<IReadOnlyList<ZaloFollowerInfo>> ListFollowersAsync(string? search, CancellationToken cancellationToken = default)
    {
        var q = db.ZaloOAFollowers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(f => f.UserId.Contains(s) || (f.SharedName != null && f.SharedName.Contains(s)) || (f.SharedPhone != null && f.SharedPhone.Contains(s)));
        }
        return (await q.OrderByDescending(f => f.LastInteractionAt ?? f.FollowedAt ?? f.CreatedAt).Take(500).ToListAsync(cancellationToken)).Select(Info).ToList();
    }

    public async Task<ZaloFollowerInfo?> GetFollowerAsync(string userId, CancellationToken cancellationToken = default) =>
        await db.ZaloOAFollowers.AsNoTracking().FirstOrDefaultAsync(f => f.UserId == userId, cancellationToken) is { } f ? Info(f) : null;

    public async Task<Result> RequestUserInfoAsync(string userId, CancellationToken cancellationToken = default)
    {
        var image = options.Value.Zalo.InfoRequestImageUrl;
        if (string.IsNullOrWhiteSpace(image))
            return Error.Validation("zalo", "Chưa cấu hình Channels:Zalo:InfoRequestImageUrl (ảnh https hiển thị trên mẫu yêu cầu thông tin – Zalo bắt buộc).");
        var sent = await tokens.CallAsync(async token =>
        {
            await zalo.RequestUserInfoAsync(token, userId, InfoRequestTitle, InfoRequestSubtitle, image, cancellationToken);
            return true;
        }, cancellationToken);
        if (sent.IsFailure) logger.LogWarning("Gửi mẫu yêu cầu thông tin Zalo tới {UserId} lỗi: {Error}", userId, sent.Error.Message);
        return sent.IsFailure ? Result.Failure(sent.Error) : Result.Success();
    }

    private static ZaloFollowerInfo Info(ZaloOAFollower f) => new(f.UserId, f.Status.ToString(), f.Source, f.FollowedAt, f.UnfollowedAt, f.LastInteractionAt,
        f.SharedName, f.SharedPhone, f.SharedAt);
}

/// <summary>
/// Xử lý một sự kiện webhook Zalo đã kiểm chữ ký, trong phiên công ty của OA (Infrastructure đặt phiên). Ghi nhanh (Zalo đòi phản hồi ≤ 2 giây) và
/// idempotent (Zalo gửi lại sự kiện khi lỗi kết nối): follow/unfollow → trạng thái quan tâm; user_send_* → tương tác gần nhất; user_submit_info → lưu
/// tên/số và phát sự kiện cho CRM. Sự kiện khác bỏ qua.
/// </summary>
public sealed class ZaloWebhookProcessor(ICommunicationDbContext db, ICurrentUser currentUser, TimeProvider clock, ILogger<ZaloWebhookProcessor> logger)
{
    public async Task<string> HandleAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var name = Str(root, "event_name") ?? "";
        var at = long.TryParse(Str(root, "timestamp"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) && ms > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : clock.GetUtcNow();
        var userId = name is "follow" or "unfollow" ? Nested(root, "follower", "id") : Nested(root, "sender", "id");
        if (string.IsNullOrWhiteSpace(userId) || userId.Length > 50) return "ignored";
        if (name is not ("follow" or "unfollow" or "user_submit_info") && !name.StartsWith("user_send_", StringComparison.Ordinal)) return "ignored";

        var follower = await db.ZaloOAFollowers.FirstOrDefaultAsync(f => f.UserId == userId, cancellationToken);
        if (follower is null) db.ZaloOAFollowers.Add(follower = ZaloOAFollower.Create(currentUser.CompanyId, userId));
        switch (name)
        {
            case "follow": follower.Followed(Str(root, "source"), at); break;
            case "unfollow": follower.Unfollowed(at); break;
            case "user_submit_info":
                var info = root.TryGetProperty("info", out var i) && i.ValueKind == JsonValueKind.Object ? i : default;
                follower.SharedInfo(info.ValueKind == JsonValueKind.Object ? Str(info, "name") : null, info.ValueKind == JsonValueKind.Object ? Str(info, "phone") : null, at);
                break;
            default: follower.Interacted(at); break;
        }
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Webhook Zalo {Event} cho người dùng {UserId}.", name, userId);
        return name;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;

    private static string? Nested(JsonElement e, string obj, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(obj, out var o) ? Str(o, name) : null;
}
