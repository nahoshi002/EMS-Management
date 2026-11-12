using Ems.SharedKernel.Domain;

namespace Ems.Modules.Security.Domain.Users;

/// <summary>[Security].[User] – tài khoản độc lập hồ sơ nhân viên (FR-IAM-001, CL01).</summary>
public sealed class User : CompanyEntity
{
    private static readonly StateMachine<UserStatus> Transitions = new StateMachine<UserStatus>("IAM_USER")
        .Allow(UserStatus.Active, UserStatus.Locked)
        .Allow(UserStatus.Locked, UserStatus.Active);

    private User() { }

    /// <summary>Tham chiếu [Human_Resource].[Employee] (phân hệ HR) – không có FK trong context này.</summary>
    public Guid? EmployeeId { get; private set; }

    public string LoginName { get; private set; } = null!;

    /// <summary>Định danh bên nhà cung cấp danh tính (OIDC sub / AD objectGUID) – KT-01.</summary>
    public string? IdentitySubject { get; private set; }

    public UserType Type { get; private set; }
    public UserStatus Status { get; private set; }

    public static User Create(Guid companyId, string loginName, UserType type, Guid? employeeId, string? identitySubject)
    {
        var user = new User { CompanyId = Guard.Required(companyId, "companyId"), Status = UserStatus.Active };
        user.Update(loginName, type, employeeId, identitySubject);
        return user;
    }

    public void Update(string loginName, UserType type, Guid? employeeId, string? identitySubject)
    {
        LoginName = Guard.Required(loginName, "loginName", 200);
        IdentitySubject = Guard.Optional(identitySubject, "identitySubject", 300);
        Type = type;
        EmployeeId = employeeId;
    }

    /// <summary>
    /// FR-IAM-007, SQ02, AC01: khóa tài khoản và thu hồi phiên; không xóa hồ sơ.
    /// Trả về bản ghi Session_Revocation để lưu cùng transaction.
    /// </summary>
    public SessionRevocation Lock(string reason, DateTimeOffset revokedAt)
    {
        Status = Transitions.Move(Status, UserStatus.Locked);
        var revocation = SessionRevocation.Create(CompanyId, Id, revokedAt, reason);
        Raise(new UserLockedEvent(LoginName, revocation.Reason, revokedAt));
        return revocation;
    }

    public void Unlock()
    {
        Status = Transitions.Move(Status, UserStatus.Active);
        Raise(new UserUnlockedEvent(LoginName));
    }
}

public sealed record UserLockedEvent(string LoginName, string Reason, DateTimeOffset RevokedAt) : DomainEvent;

public sealed record UserUnlockedEvent(string LoginName) : DomainEvent;
