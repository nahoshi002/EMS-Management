using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Security.Domain.Users;

/// <summary>
/// [Security].[User_Role] – vai trò người dùng có phạm vi và thời hạn [From, To) (CL01, FR-IAM-004).
/// Không xóa: thu hồi bằng cách đặt Effective_To (giữ lịch sử cấp quyền, FR-IAM-008).
/// </summary>
public sealed class UserRole : CompanyEntity
{
    private UserRole() { }

    public Guid UserId { get; private set; }
    public Guid RoleId { get; private set; }
    public RoleScopeType ScopeType { get; private set; }
    public Guid? ScopeId { get; private set; }
    public DateTimeOffset EffectiveFrom { get; private set; }
    public DateTimeOffset? EffectiveTo { get; private set; }

    public TimePeriod Period => TimePeriod.Create(EffectiveFrom, EffectiveTo);

    public static UserRole Create(Guid companyId, Guid userId, Guid roleId, RoleScopeType scopeType, Guid? scopeId,
        DateTimeOffset effectiveFrom, DateTimeOffset? effectiveTo)
    {
        var requiresScopeId = scopeType is RoleScopeType.Department or RoleScopeType.Assigned_Record;
        Guard.Against(requiresScopeId && scopeId is null, SecurityErrors.ScopeIdRequired);
        Guard.Against(!requiresScopeId && scopeId is not null, SecurityErrors.ScopeIdNotAllowed);
        var period = TimePeriod.Create(effectiveFrom, effectiveTo);

        return new UserRole
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            UserId = Guard.Required(userId, "userId"),
            RoleId = Guard.Required(roleId, "roleId"),
            ScopeType = scopeType,
            ScopeId = scopeId,
            EffectiveFrom = period.From,
            EffectiveTo = period.To,
        };
    }

    public bool IsEffectiveAt(DateTimeOffset instant) => Period.Contains(instant);

    /// <summary>Kết thúc hiệu lực tại thời điểm <paramref name="at"/> (thu hồi vai trò).</summary>
    public void End(DateTimeOffset at)
    {
        Guard.Against(EffectiveTo is { } to && to <= at, SecurityErrors.UserRoleAlreadyEnded);
        // Vai trò chưa bắt đầu thì kết thúc ngay tại thời điểm bắt đầu không hợp lệ với [From, To); dùng From + 1 tick.
        EffectiveTo = at > EffectiveFrom ? at : EffectiveFrom.AddTicks(1);
    }
}
