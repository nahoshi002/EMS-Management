using Ems.Modules.HumanResource.Domain;
using Ems.SharedKernel.Domain;

namespace Ems.UnitTests.HumanResource;

public class AssignmentDomainTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();

    private static EmployeeAssignment Assignment(bool primary, int fromMonth, int? toMonth) =>
        EmployeeAssignment.Create(Company, Employee, Guid.NewGuid(), Guid.NewGuid(), primary,
            new DateOnly(2026, fromMonth, 1), toMonth is { } m ? new DateOnly(2026, m, 1) : null);

    [Fact]
    public void BR_HR_01_rejects_overlapping_primary_assignments()
    {
        var existing = Assignment(primary: true, 1, null);
        var ex = Assert.Throws<DomainException>(() => AssignmentRules.EnsureSinglePrimary([existing], Assignment(true, 6, null)));
        Assert.Equal("HR_PRIMARY_ASSIGNMENT_OVERLAP", ex.Error.Code);
    }

    [Fact]
    public void FR_ORG_006_concurrent_non_primary_assignment_is_allowed()
    {
        AssignmentRules.EnsureSinglePrimary([Assignment(true, 1, null)], Assignment(primary: false, 6, null));
    }

    [Fact]
    public void BR_HR_01_back_to_back_primary_assignments_do_not_overlap_half_open()
    {
        // [01/01, 01/06) và [01/06, …): chuyển công tác đúng ngày, không chồng lấn.
        AssignmentRules.EnsureSinglePrimary([Assignment(true, 1, 6)], Assignment(true, 6, null));
    }

    [Fact]
    public void End_only_shortens_assignment()
    {
        var assignment = Assignment(true, 1, 12);

        assignment.End(new DateOnly(2026, 6, 1));
        Assert.False(assignment.IsEffectiveOn(new DateOnly(2026, 6, 1)));

        Assert.Throws<DomainException>(() => assignment.End(new DateOnly(2026, 9, 1)));  // kéo dài
        Assert.Throws<DomainException>(() => assignment.End(new DateOnly(2026, 1, 1)));  // không sau ngày bắt đầu
    }
}
