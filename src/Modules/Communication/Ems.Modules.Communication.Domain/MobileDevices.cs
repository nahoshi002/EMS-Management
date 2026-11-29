using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Communication.Domain;

/// <summary>
/// Điện thoại cài app EMS nhận thông báo đẩy (KT-05 / GĐ 7, chốt 2026-11-14: Expo Push, nội dung đẩy chỉ là câu chung "Bạn có N thông báo mới" –
/// không đưa tiêu đề thông báo ra dịch vụ bên ngoài). Một token = một dòng; đăng nhập tài khoản khác trên cùng máy chuyển token sang tài khoản mới.
/// <see cref="NotifiedUntil"/> = mốc thông báo đã đẩy: chỉ đẩy thông báo tạo sau mốc này.
/// </summary>
public sealed partial class MobileDevice
{
    public static MobileDevice Register(Guid companyId, Guid userId, string pushToken, MobileDevicePlatform platform, string? name, DateTimeOffset now)
    {
        var device = new MobileDevice
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PushToken = ValidToken(pushToken),
        };
        device.Refresh(userId, platform, name, now);
        return device;
    }

    public bool IsActive => Status == MobileDeviceStatus.Active;

    /// <summary>App đăng ký lại (mỗi lần mở/đăng nhập): gắn tài khoản hiện tại, dùng lại; đổi tài khoản thì không đẩy thông báo cũ của tài khoản mới.</summary>
    public void Refresh(Guid userId, MobileDevicePlatform platform, string? name, DateTimeOffset now)
    {
        var changedUser = UserId != userId || !IsActive;
        UserId = Guard.Required(userId, "userId");
        Platform = platform;
        Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim() is var n && n.Length > 200 ? n[..200] : name.Trim();
        LastSeenAt = now;
        Status = MobileDeviceStatus.Active;
        LastError = null;
        if (changedUser || NotifiedUntil is null) NotifiedUntil = now;
    }

    /// <summary>Đăng xuất hoặc dịch vụ đẩy báo token không còn hiệu lực.</summary>
    public void Revoke(string? reason)
    {
        Status = MobileDeviceStatus.Revoked;
        if (reason is not null) LastError = reason.Length > 500 ? reason[..500] : reason;
    }

    public void Pushed(DateTimeOffset until)
    {
        NotifiedUntil = until;
        LastError = null;
    }

    public void PushFailed(string error) => LastError = error.Length > 500 ? error[..500] : error;

    private static string ValidToken(string token)
    {
        var value = Guard.Required(token, "pushToken", 200).Trim();
        Guard.Against(!(value.StartsWith("ExponentPushToken[", StringComparison.Ordinal) || value.StartsWith("ExpoPushToken[", StringComparison.Ordinal))
            || !value.EndsWith(']'), MobileDeviceErrors.TokenInvalid);
        return value;
    }
}

public static class MobileDeviceErrors
{
    public static readonly Error TokenInvalid = Error.Validation("pushToken", "Push token không đúng định dạng Expo (ExponentPushToken[...]).");
}
