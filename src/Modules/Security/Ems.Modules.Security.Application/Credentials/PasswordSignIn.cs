using Ems.Modules.Organization.Contracts;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Credentials;

/// <summary>Băm/kiểm mật khẩu (Infrastructure dùng PasswordHasher PBKDF2 của ASP.NET Core).</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string hash, string password);
}

public enum SignInStatus
{
    /// <summary>Đúng mật khẩu. Xem <see cref="SignInResult.MustChange"/> và <see cref="SignInResult.DaysUntilExpiry"/>.</summary>
    Succeeded,

    /// <summary>Sai mã công ty/tên đăng nhập/mật khẩu, hoặc tài khoản chưa được cấp mật khẩu – không nói rõ trường nào sai.</summary>
    InvalidCredentials,

    /// <summary>Sai mật khẩu, chưa tới ngưỡng khóa; <see cref="SignInResult.RemainingAttempts"/> lần còn lại.</summary>
    WrongPassword,

    /// <summary>Đang khóa tạm tới <see cref="SignInResult.LockedUntil"/>.</summary>
    TemporarilyLocked,

    /// <summary>Tài khoản đã bị khóa (do quản trị hoặc sai sau cảnh báo) – liên hệ quản trị.</summary>
    AccountLocked,
}

public sealed record SignInResult(
    SignInStatus Status,
    Guid? UserId = null,
    Guid? CompanyId = null,
    string? LoginName = null,
    int RemainingAttempts = 0,
    DateTimeOffset? LockedUntil = null,
    bool FinalWarning = false,
    bool MustChange = false,
    int? DaysUntilExpiry = null);

/// <summary>Trạng thái mật khẩu của tài khoản đã đăng nhập (trang authorize kiểm lại trước khi cấp mã).</summary>
public sealed record CredentialState(bool Active, bool MustChange, string LoginName);

/// <summary>
/// KT-01 (chốt 2026-11-22): đăng nhập bằng tài khoản EMS. Chạy khi CHƯA có phiên nên tự lọc theo công ty (bỏ bộ lọc toàn cục) và ghi
/// Audit_Log kèm công ty/người dùng (FR-SYS-007). Không bao giờ ghi mật khẩu vào nhật ký.
/// </summary>
public sealed class PasswordSignInService(
    ISecurityDbContext db,
    IOrganizationModuleApi organization,
    IPasswordHasher hasher,
    TimeProvider clock)
{
    public const string ResourceType = "User";
    /// <summary>B12: lý do lưu vào CSDL hiển thị theo ngôn ngữ người xem (ADR-0013).</summary>
    private static readonly string PermanentLockReason = Ems.SharedKernel.Localization.LocalizedText.Encode("Nhập sai mật khẩu sau cảnh báo khóa vĩnh viễn (KT-01)");

    // Băm giả để thời gian trả lời khi sai tên đăng nhập gần bằng khi sai mật khẩu (không dò được tên tài khoản bằng thời gian).
    private static string? _dummyHash;

    public async Task<SignInResult> SignInAsync(string? companyCode, string? loginName, string? password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(companyCode) || string.IsNullOrWhiteSpace(loginName) || string.IsNullOrEmpty(password))
            return new SignInResult(SignInStatus.InvalidCredentials);

        var companyId = await organization.FindActiveCompanyIdAsync(companyCode.Trim(), cancellationToken);
        var login = loginName.Trim();
        var user = companyId is { } cid
            ? await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.CompanyId == cid && u.LoginName == login, cancellationToken)
            : null;
        var credential = user is null ? null
            : await db.UserCredentials.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.CompanyId == user.CompanyId && c.UserId == user.Id, cancellationToken);

        if (user is null || credential is null)
        {
            hasher.Verify(_dummyHash ??= hasher.Hash(Guid.NewGuid().ToString("N")), password);
            return new SignInResult(SignInStatus.InvalidCredentials);
        }

        var now = clock.GetUtcNow();
        if (user.Status != UserStatus.Active)
        {
            db.RecordAccess(user.CompanyId, user.Id, ResourceType, user.Id, "Login_Rejected_Locked");
            await db.SaveChangesAsync(cancellationToken);
            return new SignInResult(SignInStatus.AccountLocked);
        }

        if (credential.IsLocked(now))
        {
            db.RecordAccess(user.CompanyId, user.Id, ResourceType, user.Id, "Login_Rejected_Locked", new { lockedUntil = credential.LockedUntil });
            await db.SaveChangesAsync(cancellationToken);
            return new SignInResult(SignInStatus.TemporarilyLocked, LockedUntil: credential.LockedUntil, FinalWarning: credential.AtFinalWarning);
        }

        if (!hasher.Verify(credential.PasswordHash, password))
        {
            var outcome = credential.RecordFailure(now);
            db.RecordAccess(user.CompanyId, user.Id, ResourceType, user.Id, "Login_Failed",
                new { outcome = outcome.Kind, failedCount = credential.FailedCount, lockLevel = credential.LockLevel, lockedUntil = outcome.LockedUntil });
            if (outcome.Kind == FailureKind.LockPermanently)
                db.SessionRevocations.Add(user.Lock(PermanentLockReason, now)); // FR-IAM-007: khóa + thu hồi phiên cùng transaction
            await db.SaveChangesAsync(cancellationToken);

            return outcome.Kind switch
            {
                FailureKind.Counted => new SignInResult(SignInStatus.WrongPassword, RemainingAttempts: outcome.RemainingAttempts),
                FailureKind.Locked => new SignInResult(SignInStatus.TemporarilyLocked, LockedUntil: outcome.LockedUntil, FinalWarning: credential.AtFinalWarning),
                _ => new SignInResult(SignInStatus.AccountLocked),
            };
        }

        credential.RecordSuccess(now);
        db.RecordAccess(user.CompanyId, user.Id, ResourceType, user.Id, "Login_Succeeded");
        await db.SaveChangesAsync(cancellationToken);
        return new SignInResult(SignInStatus.Succeeded, user.Id, user.CompanyId, user.LoginName,
            MustChange: credential.RequiresChange(now), DaysUntilExpiry: credential.DaysUntilExpiry(now));
    }

    /// <summary>Đọc lại trạng thái lúc cấp mã (tài khoản có thể bị khóa hoặc hết hạn mật khẩu sau khi đăng nhập).</summary>
    public async Task<CredentialState?> GetStateAsync(Guid companyId, Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(u => u.CompanyId == companyId && u.Id == userId, cancellationToken);
        var credential = user is null ? null
            : await db.UserCredentials.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(c => c.CompanyId == companyId && c.UserId == userId, cancellationToken);
        if (user is null || credential is null) return null;
        return new CredentialState(user.Status == UserStatus.Active, credential.RequiresChange(clock.GetUtcNow()), user.LoginName);
    }

    /// <summary>Người dùng tự đổi mật khẩu (lần đầu, hết hạn hoặc chủ động). Kiểm mật khẩu hiện tại và chính sách độ mạnh.</summary>
    public async Task<Result> ChangePasswordAsync(Guid companyId, Guid userId, string? currentPassword, string? newPassword,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.CompanyId == companyId && u.Id == userId && u.Status == UserStatus.Active, cancellationToken);
        var credential = user is null ? null
            : await db.UserCredentials.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.CompanyId == companyId && c.UserId == userId, cancellationToken);
        if (user is null || credential is null) return Result.Failure(CredentialErrors.WrongCurrent);

        if (string.IsNullOrEmpty(currentPassword) || !hasher.Verify(credential.PasswordHash, currentPassword))
            return Result.Failure(CredentialErrors.WrongCurrent);
        if (UserCredential.CheckStrength(newPassword) is { } weak) return Result.Failure(weak);
        if (hasher.Verify(credential.PasswordHash, newPassword!)) return Result.Failure(CredentialErrors.SameAsOld);

        credential.ChangePassword(hasher.Hash(newPassword!), clock.GetUtcNow());
        db.RecordAccess(companyId, userId, ResourceType, userId, "Password_Changed");
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
