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

public static class ZaloOaErrors
{
    public static readonly Error NotConfigured = Error.Validation("zalo",
        "Chưa cấu hình ứng dụng Zalo: đặt Channels:Zalo:AppId và Channels:Zalo:SecretKey (biến môi trường) trước khi kết nối OA.");

    public static readonly Error NotConnected = Error.Conflict("ZALO_OA_NOT_CONNECTED", "Chưa kết nối Zalo OA hoặc cần kết nối lại (dán refresh token mới).");

    public static Error RefreshRejected(string detail) => Error.Conflict("ZALO_OA_REFRESH_REJECTED", $"Zalo không chấp nhận refresh token: {detail}");
}
