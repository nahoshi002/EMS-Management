using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Communication.Domain;

/// <summary>
/// Kết nối Zalo Official Account của công ty (một dòng mỗi công ty). Theo tài liệu Zalo OA OpenAPI "Xác thực và ủy quyền cho Ứng dụng" (đối chiếu
/// 2026-11-23): access token hiệu lực 25 giờ; refresh token hiệu lực 3 tháng và CHỈ DÙNG MỘT LẦN – mỗi lần làm mới, Zalo trả access token và refresh
/// token mới, token cũ mất hiệu lực. Vì vậy token phải lưu (đã mã hóa) trong CSDL, không đặt cố định trong cấu hình. Giá trị token truyền vào đây đã mã hóa.
/// </summary>
public sealed partial class ZaloOAConnection
{
    /// <summary>Refresh token Zalo cấp có hiệu lực 3 tháng kể từ lúc cấp mới.</summary>
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(90);

    public static ZaloOAConnection Create(Guid companyId) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), Status = ZaloOAConnectionStatus.Disconnected };

    /// <summary>Quản trị dán refresh token mới (lấy từ Zalo API Explorer hoặc OAuth v4): bắt đầu lại vòng làm mới.</summary>
    public void Connect(string encryptedRefreshToken, string? oaId, DateTimeOffset now)
    {
        RefreshToken = Guard.Required(encryptedRefreshToken, "refreshToken", int.MaxValue);
        RefreshTokenExpiresAt = now + RefreshTokenLifetime;
        AccessToken = null;
        AccessTokenExpiresAt = null;
        OAId = string.IsNullOrWhiteSpace(oaId) ? OAId : Guard.Optional(oaId, "oaId", 50)?.Trim();
        LastError = null;
        Status = ZaloOAConnectionStatus.Active;
    }

    /// <summary>Làm mới thành công: lưu cặp token mới (refresh token cũ đã mất hiệu lực phía Zalo).</summary>
    public void Refreshed(string encryptedAccessToken, DateTimeOffset accessExpiresAt, string encryptedRefreshToken, DateTimeOffset now)
    {
        AccessToken = Guard.Required(encryptedAccessToken, "accessToken", int.MaxValue);
        AccessTokenExpiresAt = accessExpiresAt;
        RefreshToken = Guard.Required(encryptedRefreshToken, "refreshToken", int.MaxValue);
        RefreshTokenExpiresAt = now + RefreshTokenLifetime;
        LastRefreshedAt = now;
        LastError = null;
        Status = ZaloOAConnectionStatus.Active;
    }

    /// <summary>Zalo từ chối refresh token (hết hạn, đã dùng, OA thu hồi quyền): phải kết nối lại; lỗi mạng tạm thời thì giữ Active.</summary>
    public void RefreshFailed(string error, bool reconnectRequired)
    {
        LastError = string.IsNullOrWhiteSpace(error) ? "Lỗi không xác định" : error.Length > 500 ? error[..500] : error;
        if (reconnectRequired)
        {
            Status = ZaloOAConnectionStatus.Reconnect_Required;
            AccessToken = null;
            AccessTokenExpiresAt = null;
        }
    }

    /// <summary>Ghi nhận OA ID từ sự kiện webhook đã ký đúng (khi quản trị chưa nhập lúc kết nối).</summary>
    public void SetOaId(string oaId) => OAId ??= Guard.Required(oaId, "oaId", 50).Trim();

    /// <summary>Ngắt kết nối: xóa token đã lưu (không xóa dòng).</summary>
    public void Disconnect()
    {
        AccessToken = null;
        AccessTokenExpiresAt = null;
        RefreshToken = null;
        RefreshTokenExpiresAt = null;
        Status = ZaloOAConnectionStatus.Disconnected;
    }

    /// <summary>Access token còn dùng được ít nhất <paramref name="margin"/> nữa.</summary>
    public bool HasUsableAccessToken(DateTimeOffset now, TimeSpan margin) =>
        Status == ZaloOAConnectionStatus.Active && AccessToken is not null && AccessTokenExpiresAt is { } exp && exp - now > margin;
}

/// <summary>Một tham số của mẫu ZBS theo Zalo ("listParams" của API lấy chi tiết template).</summary>
public sealed record ZaloTemplateParam(string Name, bool Required, int? MaxLength, string? Type);

/// <summary>
/// Mẫu tin ZBS Template Message (tài liệu Zalo "ZBS Template Message", đối chiếu 2026-11-23 – thay ZNS từ 01/01/2026). Nội dung mẫu do Zalo duyệt; EMS chỉ
/// điền tham số: mỗi tham số một chuỗi có biến {{Contact_Name}}, {{Customer_Name}}, {{Message}}, {{Today}}. Đồng bộ lại không ghi đè cách điền đã đặt.
/// </summary>
public sealed partial class ZaloTemplate
{
    /// <summary>Biến EMS dùng được khi điền tham số mẫu.</summary>
    public static readonly IReadOnlyList<string> Variables = ["Contact_Name", "Customer_Name", "Message", "Today"];

    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

    public static ZaloTemplate Create(Guid companyId, string zaloId) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), ZaloId = Guard.Required(zaloId, "zaloId", 50), Name = zaloId, Status = ZaloTemplateStatus.Active };

    /// <summary>Cập nhật theo dữ liệu Zalo trả về (tên, trạng thái duyệt, loại tin, đơn giá, tham số).</summary>
    public void Synced(string name, string? zaloStatus, string? tag, decimal? price, IReadOnlyList<ZaloTemplateParam> parameters, string? previewUrl,
        DateTimeOffset now)
    {
        Name = Guard.Required(string.IsNullOrWhiteSpace(name) ? ZaloId : name, "name", 200);
        ZaloStatus = Guard.Optional(zaloStatus, "zaloStatus", 30);
        Tag = Guard.Optional(tag, "tag", 30);
        Price = price;
        Params = System.Text.Json.JsonSerializer.Serialize(parameters, Json);
        PreviewUrl = previewUrl is { Length: > 500 } ? null : previewUrl;
        LastSyncedAt = now;
        Status = ZaloTemplateStatus.Active;
        if (!IsUsable) IsFallback = false;
    }

    /// <summary>Không còn trong danh sách mẫu của OA trên Zalo.</summary>
    public void Removed(DateTimeOffset now)
    {
        Status = ZaloTemplateStatus.Removed;
        IsFallback = false;
        LastSyncedAt = now;
    }

    public IReadOnlyList<ZaloTemplateParam> GetParameters() =>
        string.IsNullOrWhiteSpace(Params) ? [] : System.Text.Json.JsonSerializer.Deserialize<List<ZaloTemplateParam>>(Params, Json) ?? [];

    public IReadOnlyDictionary<string, string> GetMapping() =>
        string.IsNullOrWhiteSpace(ParamMap) ? new Dictionary<string, string>() : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(ParamMap, Json) ?? [];

    /// <summary>Đặt cách điền tham số (chỉ tham số có trong mẫu) và có dùng làm mẫu dự phòng không. Mẫu dự phòng phải dùng được.</summary>
    public void Configure(IReadOnlyDictionary<string, string> mapping, bool isFallback)
    {
        var names = GetParameters().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var unknown = mapping.Keys.FirstOrDefault(k => !names.Contains(k));
        Guard.Against(unknown is not null, Error.Validation("mapping", Texts.F("Mẫu không có tham số '{0}'.", unknown)));
        var clean = mapping.Where(m => !string.IsNullOrWhiteSpace(m.Value)).ToDictionary(m => m.Key, m => m.Value.Trim());
        Guard.Against(clean.Values.Any(v => v.Length > 500), Error.Validation("mapping", "Nội dung điền một tham số tối đa 500 ký tự."));
        ParamMap = System.Text.Json.JsonSerializer.Serialize(clean, Json);
        Guard.Against(isFallback && !IsUsable, CommunicationErrors.ZaloTemplateNotUsable);
        IsFallback = isFallback;
    }

    public void ClearFallback() => IsFallback = false;

    /// <summary>Dùng gửi được: còn trên Zalo, Zalo đã duyệt (ENABLE), mọi tham số bắt buộc đã có cách điền.</summary>
    public bool IsUsable =>
        Status == ZaloTemplateStatus.Active && string.Equals(ZaloStatus, "ENABLE", StringComparison.OrdinalIgnoreCase)
        && GetParameters().Where(p => p.Required).All(p => GetMapping().ContainsKey(p.Name));

    /// <summary>Điền tham số từ biến; cắt theo độ dài tối đa của Zalo; tham số bắt buộc rỗng → lỗi (không gửi).</summary>
    public Result<Dictionary<string, string>> Render(IReadOnlyDictionary<string, string> variables)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        var mapping = GetMapping();
        foreach (var p in GetParameters())
        {
            var value = mapping.TryGetValue(p.Name, out var expression) ? Fill(expression, variables) : "";
            if (p.MaxLength is > 0 and var max && value.Length > max) value = value[..max];
            if (p.Required && string.IsNullOrWhiteSpace(value))
                return Error.Validation("templateData", Texts.F("Tham số bắt buộc '{0}' của mẫu ZBS rỗng.", p.Name));
            if (!string.IsNullOrEmpty(value)) data[p.Name] = value;
        }
        return data;
    }

    private static string Fill(string expression, IReadOnlyDictionary<string, string> variables)
    {
        var text = expression;
        foreach (var (key, value) in variables) text = text.Replace("{{" + key + "}}", value, StringComparison.Ordinal);
        return text.Trim();
    }
}

/// <summary>
/// Người dùng Zalo quan tâm / tương tác với OA, cập nhật từ webhook (tài liệu Zalo OA "Webhook", đối chiếu 2026-11-23): follow/unfollow, user_send_*,
/// user_submit_info. Chia sẻ thông tin có số điện thoại → sự kiện để CRM tự gắn người liên hệ trùng số.
/// </summary>
public sealed partial class ZaloOAFollower
{
    public static ZaloOAFollower Create(Guid companyId, string userId) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), UserId = Guard.Required(userId, "userId", 50), Status = ZaloOAFollowerStatus.Unknown };

    public void Followed(string? source, DateTimeOffset at)
    {
        Status = ZaloOAFollowerStatus.Following;
        Source = source is { Length: > 30 } ? source[..30] : source;
        FollowedAt = at;
    }

    public void Unfollowed(DateTimeOffset at)
    {
        Status = ZaloOAFollowerStatus.Unfollowed;
        UnfollowedAt = at;
    }

    public void Interacted(DateTimeOffset at)
    {
        if (LastInteractionAt is null || at > LastInteractionAt) LastInteractionAt = at;
    }

    /// <summary>Người dùng gửi thông tin qua mẫu "yêu cầu thông tin": lưu tên/số và phát sự kiện cho CRM.</summary>
    public void SharedInfo(string? name, string? phone, DateTimeOffset at)
    {
        SharedName = string.IsNullOrWhiteSpace(name) ? SharedName : name.Trim() is { Length: > 200 } n ? n[..200] : name.Trim();
        SharedPhone = string.IsNullOrWhiteSpace(phone) ? SharedPhone : phone.Trim() is { Length: > 20 } p ? p[..20] : phone.Trim();
        SharedAt = at;
        Interacted(at);
        Raise(new ZaloUserInfoSharedEvent(Id, UserId, SharedName, SharedPhone, at));
    }
}

/// <summary>Người dùng Zalo chia sẻ thông tin với OA – Worker chuyển cho CRM (gắn người liên hệ trùng số điện thoại). Chống trùng theo người dùng + thời điểm.</summary>
public sealed record ZaloUserInfoSharedEvent(Guid FollowerId, string UserId, string? Name, string? Phone, DateTimeOffset SharedAt) : DomainEvent
{
    public override string? DeduplicationKey => $"ZaloUserInfoShared:{FollowerId:N}:{SharedAt.ToUnixTimeMilliseconds()}";
}

public static class ZaloOaErrors
{
    public static readonly Error NotConfigured = Error.Validation("zalo",
        "Chưa cấu hình ứng dụng Zalo: đặt Channels:Zalo:AppId và Channels:Zalo:SecretKey (biến môi trường) trước khi kết nối OA.");

    public static readonly Error NotConnected = Error.Conflict("ZALO_OA_NOT_CONNECTED", "Chưa kết nối Zalo OA hoặc cần kết nối lại (dán refresh token mới).");

    public static Error ApiFailed(string detail) => Error.BusinessRule("ZALO_API_FAILED", detail);

    public static Error RefreshRejected(string detail) => Error.Conflict("ZALO_OA_REFRESH_REJECTED", Texts.F("Zalo không chấp nhận refresh token: {0}", detail));
}
