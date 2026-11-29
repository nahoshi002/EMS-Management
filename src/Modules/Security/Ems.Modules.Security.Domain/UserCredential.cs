using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

using Ems.Modules.Security.Domain.Users;

namespace Ems.Modules.Security.Domain;

/// <summary>
/// [Security].[User_Credential] – mật khẩu tài khoản riêng của EMS (KT-01, chốt 2026-11-22: tài khoản EMS cho mọi người, nối AD sau).
/// Chỉ lưu mã băm; quy tắc mật khẩu và khóa khi nhập sai theo quyết định của chủ nghiệp vụ:
/// <list type="bullet">
/// <item>Tối thiểu 8 ký tự, có ít nhất 1 chữ in hoa và 1 ký tự đặc biệt.</item>
/// <item>Sai 5 lần → khóa 5 phút; mỗi lần sai tiếp sau khi hết khóa → 10, 15, 30, 60 phút; hết khóa 60 phút thì cảnh báo, sai nữa → khóa vĩnh viễn
///   (khóa tài khoản – quản trị mở khóa). Đăng nhập đúng hoặc quản trị mở khóa → về lại từ đầu.</item>
/// <item>Bắt đổi mật khẩu ở lần đăng nhập đầu (và sau khi quản trị cấp mật khẩu tạm); hết hạn sau 180 ngày, báo trước 15 ngày.</item>
/// </list>
/// </summary>
public sealed partial class UserCredential
{
    public const int MinLength = 8;
    public const int FailuresBeforeLock = 5;
    public const int MaxAgeDays = 180;
    public const int WarnDaysBeforeExpiry = 15;

    /// <summary>Thời gian khóa theo bậc: bậc 1 = 5 phút … bậc 5 = 60 phút; bậc 6 = đã cảnh báo, sai nữa khóa vĩnh viễn.</summary>
    public static readonly IReadOnlyList<int> LockMinutes = [5, 10, 15, 30, 60];

    /// <summary>Mật khẩu do quản trị cấp (tạm) – người dùng buộc đổi ở lần đăng nhập kế tiếp.</summary>
    public static UserCredential Issue(Guid companyId, Guid userId, string passwordHash, DateTimeOffset now) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        UserId = Guard.Required(userId, "userId"),
        PasswordHash = Guard.Required(passwordHash, "passwordHash", 500),
        PasswordChangedAt = now,
        MustChange = true,
    };

    /// <summary>Kiểm độ mạnh (trước khi băm). Trả lỗi đầu tiên gặp, null nếu đạt.</summary>
    public static Error? CheckStrength(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength) return CredentialErrors.TooShort;
        if (!password.Any(char.IsUpper)) return CredentialErrors.NoUppercase;
        if (password.All(char.IsLetterOrDigit)) return CredentialErrors.NoSpecial;
        return null;
    }

    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    /// <summary>Đã qua lần khóa 60 phút: lần sai tiếp theo sẽ khóa vĩnh viễn (trang đăng nhập cảnh báo).</summary>
    public bool AtFinalWarning => LockLevel > LockMinutes.Count;

    public bool IsExpired(DateTimeOffset now) => now >= PasswordChangedAt.AddDays(MaxAgeDays);

    /// <summary>Số ngày còn lại tới hạn đổi mật khẩu nếu đang trong 15 ngày báo trước; null nếu chưa tới lúc báo.</summary>
    public int? DaysUntilExpiry(DateTimeOffset now)
    {
        var remaining = PasswordChangedAt.AddDays(MaxAgeDays) - now;
        return remaining <= TimeSpan.FromDays(WarnDaysBeforeExpiry) && remaining > TimeSpan.Zero ? (int)Math.Ceiling(remaining.TotalDays) : null;
    }

    /// <summary>Phải đổi mật khẩu trước khi vào hệ thống: lần đầu / mật khẩu tạm, hoặc đã quá 180 ngày.</summary>
    public bool RequiresChange(DateTimeOffset now) => MustChange || IsExpired(now);

    /// <summary>Đăng nhập đúng: xóa đếm sai và bậc khóa.</summary>
    public void RecordSuccess(DateTimeOffset now)
    {
        FailedCount = 0;
        LockLevel = 0;
        LockedUntil = null;
        LastLoginAt = now;
    }

    /// <summary>
    /// Đăng nhập sai (chỉ gọi khi không đang bị khóa). Trả kết quả để trang đăng nhập hiển thị; <see cref="FailureOutcome.LockPermanently"/>
    /// = nơi gọi khóa tài khoản (User.Lock) trong cùng giao dịch.
    /// </summary>
    public FailureOutcome RecordFailure(DateTimeOffset now)
    {
        LastFailedAt = now;
        if (LockLevel == 0)
        {
            FailedCount++;
            if (FailedCount < FailuresBeforeLock) return new FailureOutcome(FailureKind.Counted, FailuresBeforeLock - FailedCount, null);
            return Escalate(now);
        }
        // Đã từng bị khóa và hết hạn khóa: mỗi lần sai lên bậc kế tiếp.
        if (AtFinalWarning)
        {
            LockedUntil = null;
            return new FailureOutcome(FailureKind.LockPermanently, 0, null);
        }
        return Escalate(now);
    }

    private FailureOutcome Escalate(DateTimeOffset now)
    {
        LockLevel++;
        if (LockLevel > LockMinutes.Count)
        {
            // Không còn bậc khóa tạm: đây chính là lần sai sau cảnh báo.
            return new FailureOutcome(FailureKind.LockPermanently, 0, null);
        }
        LockedUntil = now.AddMinutes(LockMinutes[LockLevel - 1]);
        if (LockLevel == LockMinutes.Count) LockLevel++; // sau lần khóa 60 phút: chuyển sang bậc cảnh báo
        return new FailureOutcome(FailureKind.Locked, 0, LockedUntil);
    }

    /// <summary>Người dùng đổi mật khẩu (đã xác thực mật khẩu cũ ở tầng ứng dụng).</summary>
    public void ChangePassword(string newHash, DateTimeOffset now)
    {
        PasswordHash = Guard.Required(newHash, "passwordHash", 500);
        PasswordChangedAt = now;
        MustChange = false;
    }

    /// <summary>Quản trị cấp mật khẩu tạm: buộc đổi, xóa trạng thái khóa.</summary>
    public void ResetTemporary(string newHash, DateTimeOffset now)
    {
        PasswordHash = Guard.Required(newHash, "passwordHash", 500);
        PasswordChangedAt = now;
        MustChange = true;
        ClearLock();
    }

    /// <summary>Quản trị mở khóa tài khoản: về lại từ đầu.</summary>
    public void ClearLock()
    {
        FailedCount = 0;
        LockLevel = 0;
        LockedUntil = null;
    }
}

public enum FailureKind
{
    /// <summary>Sai nhưng chưa tới ngưỡng khóa; <c>RemainingAttempts</c> = số lần còn được thử.</summary>
    Counted,

    /// <summary>Bị khóa tạm tới <c>LockedUntil</c>.</summary>
    Locked,

    /// <summary>Sai sau cảnh báo – khóa tài khoản vĩnh viễn.</summary>
    LockPermanently,
}

public sealed record FailureOutcome(FailureKind Kind, int RemainingAttempts, DateTimeOffset? LockedUntil);

public static class CredentialErrors
{
    public static readonly Error TooShort = Error.Validation("newPassword", $"Mật khẩu tối thiểu {UserCredential.MinLength} ký tự.");
    public static readonly Error NoUppercase = Error.Validation("newPassword", "Mật khẩu phải có ít nhất 1 chữ in hoa.");
    public static readonly Error NoSpecial = Error.Validation("newPassword", "Mật khẩu phải có ít nhất 1 ký tự đặc biệt (vd ! @ # $ %).");
    public static readonly Error SameAsOld = Error.Validation("newPassword", "Mật khẩu mới phải khác mật khẩu hiện tại.");
    public static readonly Error WrongCurrent = Error.Validation("currentPassword", "Mật khẩu hiện tại không đúng.");
}
