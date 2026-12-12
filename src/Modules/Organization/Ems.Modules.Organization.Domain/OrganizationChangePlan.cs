using Ems.SharedKernel.Domain;

namespace Ems.Modules.Organization.Domain;

/// <summary>
/// [Organization].[Organization_Change_Plan] – phương án thay đổi đơn vị đang có (C4 – chốt 2026-12-12, AC11 "Lập phương án và ngày hiệu lực → Trình và duyệt
/// → Đến ngày hiệu lực → Áp dụng cơ cấu → Giữ dữ liệu lịch sử"). Lập mới đơn vị vẫn theo phương án thành lập (Department Draft – FR-ORG-005).
/// <code>
/// Draft ─duyệt (SYS)→ Approved ─tới ngày hiệu lực, áp dụng được→ Applied
///                              ─tới ngày hiệu lực, không áp dụng được (vòng lặp, còn nhân sự…)→ Failed
/// Draft | Approved ─hủy (lý do)→ Cancelled
/// </code>
/// Áp dụng ghi lại cấp trên/tên trước thay đổi (lịch sử); không sửa/xóa phương án đã áp dụng.
/// </summary>
public sealed partial class OrganizationChangePlan
{
    private static readonly StateMachine<OrganizationChangePlanStatus> Transitions = new StateMachine<OrganizationChangePlanStatus>("ORG_CHANGE_PLAN")
        .Allow(OrganizationChangePlanStatus.Draft, OrganizationChangePlanStatus.Approved, OrganizationChangePlanStatus.Cancelled)
        .Allow(OrganizationChangePlanStatus.Approved, OrganizationChangePlanStatus.Applied, OrganizationChangePlanStatus.Failed,
            OrganizationChangePlanStatus.Cancelled);

    public static OrganizationChangePlan Create(Guid companyId, Guid departmentId, OrganizationChangePlanType type, Guid? newParentDepartmentId,
        string? newName, DateOnly effectiveDate, string reason)
    {
        var name = string.IsNullOrWhiteSpace(newName) ? null : newName.Trim();
        switch (type)
        {
            case OrganizationChangePlanType.Rename:
                Guard.Against(name is null, OrganizationErrors.ChangePlanNameRequired);
                Guard.Against(newParentDepartmentId is not null, OrganizationErrors.ChangePlanOneChange);
                break;
            case OrganizationChangePlanType.Reparent:
                Guard.Against(name is not null, OrganizationErrors.ChangePlanOneChange);
                break;
            default:
                Guard.Against(name is not null || newParentDepartmentId is not null, OrganizationErrors.ChangePlanOneChange);
                break;
        }
        return new OrganizationChangePlan
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            DepartmentId = Guard.Required(departmentId, "departmentId"),
            Type = type,
            NewParentDepartmentId = type == OrganizationChangePlanType.Reparent ? newParentDepartmentId : null,
            NewName = name is null ? null : Guard.Required(name, "newName", 200),
            EffectiveDate = effectiveDate,
            Reason = Guard.Required(reason, "reason", 1000),
            Status = OrganizationChangePlanStatus.Draft,
        };
    }

    /// <summary>Chưa áp dụng và chưa hủy – một đơn vị chỉ có một phương án mở tại một thời điểm.</summary>
    public bool IsOpen => Status is OrganizationChangePlanStatus.Draft or OrganizationChangePlanStatus.Approved;

    public bool IsDraft => Status == OrganizationChangePlanStatus.Draft;

    public bool IsDue(DateOnly today) => Status == OrganizationChangePlanStatus.Approved && EffectiveDate <= today;

    /// <summary>AC11 "Trình và duyệt phương án": quy trình SYS được duyệt → chờ ngày hiệu lực.</summary>
    public void Approve() => Status = Transitions.Move(Status, OrganizationChangePlanStatus.Approved);

    /// <summary>AC11 "Áp dụng cơ cấu … Giữ dữ liệu lịch sử": ghi giá trị trước thay đổi.</summary>
    public void MarkApplied(Guid? oldParentDepartmentId, string oldName, DateTimeOffset appliedAt)
    {
        Status = Transitions.Move(Status, OrganizationChangePlanStatus.Applied);
        OldParentDepartmentId = oldParentDepartmentId;
        OldName = oldName;
        AppliedAt = appliedAt;
    }

    /// <summary>Tới ngày hiệu lực nhưng điều kiện không còn đúng: không áp dụng, ghi lý do để lập phương án mới.</summary>
    public void Fail(string note)
    {
        Status = Transitions.Move(Status, OrganizationChangePlanStatus.Failed);
        Note = Guard.Required(note.Length > 1000 ? note[..1000] : note, "note", 1000);
    }

    public void Cancel(string reason)
    {
        Status = Transitions.Move(Status, OrganizationChangePlanStatus.Cancelled);
        Note = Guard.Required(reason, "reason", 1000);
    }
}
