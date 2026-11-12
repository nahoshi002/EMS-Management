using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Departments;
using Ems.SharedKernel.Domain;

namespace Ems.UnitTests.Organization;

public class DepartmentDomainTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    // Cây: A ← B ← C (A là gốc).
    private static readonly Dictionary<Guid, Guid?> Tree = new() { [A] = null, [B] = A, [C] = B };

    [Fact]
    public void BR_ORG_01_rejects_self_parent()
    {
        var ex = Assert.Throws<DomainException>(() => DepartmentHierarchy.EnsureNoCycle(A, A, Tree));
        Assert.Equal("ORG_DEPARTMENT_SELF_PARENT", ex.Error.Code);
    }

    [Fact]
    public void BR_ORG_01_rejects_moving_ancestor_under_descendant()
    {
        var ex = Assert.Throws<DomainException>(() => DepartmentHierarchy.EnsureNoCycle(A, C, Tree));
        Assert.Equal("ORG_DEPARTMENT_CYCLE", ex.Error.Code);
    }

    [Fact]
    public void BR_ORG_01_allows_valid_move_and_moving_to_root()
    {
        DepartmentHierarchy.EnsureNoCycle(C, A, Tree);
        DepartmentHierarchy.EnsureNoCycle(B, null, Tree);
    }

    [Fact]
    public void BR_ORG_01_detects_existing_corrupted_cycle()
    {
        var corrupted = new Dictionary<Guid, Guid?> { [A] = B, [B] = A };
        Assert.Throws<DomainException>(() => DepartmentHierarchy.EnsureNoCycle(C, A, corrupted));
    }

    [Fact]
    public void Department_effective_period_is_half_open()
    {
        var department = Department.Create(Guid.NewGuid(), "KHTH", "Kế hoạch", null, null,
            new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), null);

        Assert.True(department.IsEffectiveOn(new DateOnly(2026, 12, 31)));
        Assert.False(department.IsEffectiveOn(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void Department_status_transitions_are_guarded()
    {
        var department = Department.Create(Guid.NewGuid(), "KHTH", "Kế hoạch", null, null, new DateOnly(2026, 1, 1), null, null);

        // FR-ORG-005: phương án thành lập không tự kích hoạt/ngừng được – chỉ qua duyệt.
        Assert.Equal(OrganizationStatus.Draft, department.Status);
        Assert.Equal("ORG_DEPARTMENT_REQUIRES_APPROVAL",
            Assert.Throws<DomainException>(() => department.ChangeStatus(OrganizationStatus.Active)).Error.Code);
        department.ApproveEstablishment();
        Assert.Throws<DomainException>(() => department.ApproveEstablishment()); // không duyệt lặp
        Assert.Throws<DomainException>(() => department.ChangeStatus(OrganizationStatus.Draft));

        department.ChangeStatus(OrganizationStatus.Inactive);
        Assert.Equal(OrganizationStatus.Inactive, department.Status);

        var ex = Assert.Throws<DomainException>(() => department.ChangeStatus(OrganizationStatus.Inactive));
        Assert.Equal("ORG_DEPARTMENT_INVALID_STATUS_TRANSITION", ex.Error.Code);
    }

    [Fact]
    public void Company_rejects_unknown_time_zone()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Ems.Modules.Organization.Domain.Companies.Company.Create("NAH", "NAH", "Mars/Olympus"));
        Assert.Equal("VALIDATION_FAILED", ex.Error.Code);
    }
}
