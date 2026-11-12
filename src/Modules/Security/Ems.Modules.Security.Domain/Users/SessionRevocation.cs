using Ems.SharedKernel.Domain;

namespace Ems.Modules.Security.Domain.Users;

/// <summary>
/// [Security].[Session_Revocation] – bảng chỉ thêm. Mọi token phát hành trước Revoked_At bị từ chối
/// (FR-IAM-007, NFR-SEC-002).
/// </summary>
public sealed class SessionRevocation : AppendOnlyEntity
{
    private SessionRevocation() { }

    public Guid UserId { get; private set; }
    public DateTimeOffset RevokedAt { get; private set; }
    public string Reason { get; private set; } = null!;

    internal static SessionRevocation Create(Guid companyId, Guid userId, DateTimeOffset revokedAt, string reason) => new()
    {
        CompanyId = companyId,
        UserId = userId,
        RevokedAt = revokedAt,
        Reason = Guard.Required(reason, "reason", 500),
    };
}
