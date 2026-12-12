using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Organization.Domain.Departments;

/// <summary>
/// [Organization].[Department] – cơ cấu tổ chức có hiệu lực (FR-ORG-002, BR-ORG-01, AC11).
/// Ngày hiệu lực theo khoảng [From, To).
/// </summary>
public sealed class Department : CompanyEntity
{
    private static readonly StateMachine<OrganizationStatus> Transitions = OrganizationStatusRules.For("ORG_DEPARTMENT");

    private Department() { }

    public Guid? BranchId { get; private set; }
    public Guid? ParentDepartmentId { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }

    /// <summary>Tham chiếu [Human_Resource].[Employee] (phân hệ HR) – không có FK trong EF, kiểm tra ở tầng ứng dụng.</summary>
    public Guid? ManagerEmployeeId { get; private set; }

    public OrganizationStatus Status { get; private set; }

    public DatePeriod Period => DatePeriod.Create(EffectiveFrom, EffectiveTo);

    /// <summary>
    /// Lập phương án thành lập (Draft) – FR-ORG-005, AC11 "Lập phương án và ngày hiệu lực". Phòng ban mới chưa có cấp dưới
    /// nên không thể tạo vòng lặp. Thành lập có hiệu lực sau khi được duyệt (<see cref="ApproveEstablishment"/>).
    /// </summary>
    public static Department Create(Guid companyId, string code, string name, Guid? branchId, Guid? parentDepartmentId,
        DateOnly effectiveFrom, DateOnly? effectiveTo, Guid? managerEmployeeId)
    {
        var department = new Department
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ParentDepartmentId = parentDepartmentId,
            Status = OrganizationStatus.Draft,
        };
        department.UpdateDetails(code, name, branchId, effectiveFrom, effectiveTo, managerEmployeeId);
        return department;
    }

    public void UpdateDetails(string code, string name, Guid? branchId, DateOnly effectiveFrom, DateOnly? effectiveTo,
        Guid? managerEmployeeId)
    {
        var period = DatePeriod.Create(effectiveFrom, effectiveTo);
        Code = Guard.Required(code, "code", 30);
        Name = Guard.Required(name, "name", 200);
        BranchId = branchId;
        EffectiveFrom = period.From;
        EffectiveTo = period.To;
        ManagerEmployeeId = managerEmployeeId;
    }

    /// <summary>Đổi cấp trên; <paramref name="parentOf"/> là bản đồ Id → cấp trên của mọi phòng ban trong công ty.</summary>
    public void ChangeParent(Guid? newParentId, IReadOnlyDictionary<Guid, Guid?> parentOf)
    {
        DepartmentHierarchy.EnsureNoCycle(Id, newParentId, parentOf);
        ParentDepartmentId = newParentId;
    }

    /// <summary>C4 (AC11 "Áp dụng cơ cấu"): đổi tên theo phương án đã duyệt tới ngày hiệu lực.</summary>
    public void Rename(string name) => Name = Guard.Required(name, "name", 200);

    /// <summary>
    /// C4 (AC11): ngừng đơn vị theo phương án đã duyệt tới ngày hiệu lực – trạng thái Inactive và kết thúc khoảng hiệu lực [From, To) tại ngày đó (nếu ngày
    /// đó nằm trong khoảng), để cây đơn vị tại một ngày trước đó vẫn đúng (FR-ORG-002).
    /// </summary>
    public void Deactivate(DateOnly effectiveDate)
    {
        Guard.Against(IsDraft, OrganizationErrors.DepartmentRequiresApproval);
        Status = Transitions.Move(Status, OrganizationStatus.Inactive);
        if (effectiveDate > EffectiveFrom && (EffectiveTo is null || EffectiveTo > effectiveDate)) EffectiveTo = effectiveDate;
    }

    public bool IsEffectiveOn(DateOnly date) => Period.Contains(date);

    public bool IsDraft => Status == OrganizationStatus.Draft;

    /// <summary>Ngừng/dùng lại đơn vị đã thành lập. Phương án thành lập (Draft) chỉ chuyển Active qua duyệt.</summary>
    public void ChangeStatus(OrganizationStatus status)
    {
        Guard.Against(IsDraft || status == OrganizationStatus.Draft, OrganizationErrors.DepartmentRequiresApproval);
        Status = Transitions.Move(Status, status);
    }

    /// <summary>AC11 "Trình và duyệt phương án": quy trình được duyệt → đơn vị Active, áp dụng từ Effective_From.</summary>
    public void ApproveEstablishment()
    {
        Guard.Against(!IsDraft, OrganizationErrors.DepartmentNotDraft);
        Status = OrganizationStatus.Active;
    }
}
