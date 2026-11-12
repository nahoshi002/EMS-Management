using Ems.SharedKernel.Domain;

namespace Ems.Modules.Security.Domain.Users;

/// <summary>
/// [Security].[Delegation] – ủy quyền xử lý có thời hạn [From, To) (FR-IAM-006, NV-02 đã chốt phương án):
/// <list type="bullet">
/// <item>Scope_Type = <see cref="AllScope"/> hoặc tên loại hồ sơ của quy trình (vd "Document").</item>
/// <item>Hết thời hạn thì quyền chấm dứt (tính lúc thao tác); thu hồi sớm bằng <see cref="Revoke"/>, không xóa.</item>
/// <item>Không ủy quyền tiếp: chỉ ủy quyền trực tiếp từ người được giao việc mới có hiệu lực.</item>
/// </list>
/// </summary>
public sealed class Delegation : CompanyEntity
{
    public const string AllScope = "All";

    private static readonly StateMachine<DelegationStatus> Transitions = new StateMachine<DelegationStatus>("IAM_DELEGATION")
        .Allow(DelegationStatus.Active, DelegationStatus.Revoked);

    private Delegation() { }

    public Guid FromUserId { get; private set; }
    public Guid ToUserId { get; private set; }
    public string ScopeType { get; private set; } = null!;
    public DateTimeOffset EffectiveFrom { get; private set; }
    public DateTimeOffset EffectiveTo { get; private set; }
    public DelegationStatus Status { get; private set; }

    public static Delegation Create(Guid companyId, Guid fromUserId, Guid toUserId, string scopeType,
        DateTimeOffset effectiveFrom, DateTimeOffset effectiveTo)
    {
        Guard.Against(fromUserId == toUserId, SecurityErrors.DelegationToSelf);
        Guard.Against(effectiveTo <= effectiveFrom, SecurityErrors.DelegationPeriodInvalid);
        return new Delegation
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            FromUserId = Guard.Required(fromUserId, "fromUserId"),
            ToUserId = Guard.Required(toUserId, "toUserId"),
            ScopeType = Guard.Required(scopeType, "scopeType", 50),
            EffectiveFrom = effectiveFrom,
            EffectiveTo = effectiveTo,
            Status = DelegationStatus.Active,
        };
    }

    /// <summary>Có hiệu lực cho loại hồ sơ <paramref name="resourceType"/> tại thời điểm <paramref name="at"/>.</summary>
    public bool Covers(string resourceType, DateTimeOffset at) =>
        Status == DelegationStatus.Active && EffectiveFrom <= at && at < EffectiveTo
        && (ScopeType == AllScope || ScopeType == resourceType);

    public void Revoke() => Status = Transitions.Move(Status, DelegationStatus.Revoked);
}
