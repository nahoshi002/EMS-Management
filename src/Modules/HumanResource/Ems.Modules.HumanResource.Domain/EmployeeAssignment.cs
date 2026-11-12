using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Time;

namespace Ems.Modules.HumanResource.Domain;

/// <summary>
/// Phân công vị trí theo thời gian [From, To) (FR-HR-004, FR-ORG-006, CL02). Không sửa lịch sử: kết thúc bằng
/// <see cref="End"/>, điều chuyển = kết thúc phân công cũ + tạo phân công mới.
/// </summary>
public sealed partial class EmployeeAssignment
{
    public DatePeriod Period => DatePeriod.Create(EffectiveFrom, EffectiveTo);

    public static EmployeeAssignment Create(Guid companyId, Guid employeeId, Guid positionId, Guid departmentId, bool isPrimary,
        DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        var period = DatePeriod.Create(effectiveFrom, effectiveTo);
        return new EmployeeAssignment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            PositionId = Guard.Required(positionId, "positionId"),
            DepartmentId = Guard.Required(departmentId, "departmentId"),
            IsPrimary = isPrimary,
            EffectiveFrom = period.From,
            EffectiveTo = period.To,
        };
    }

    public bool IsEffectiveOn(DateOnly date) => Period.Contains(date);

    /// <summary>CL02 Employee_Assignment_End(): đặt ngày kết thúc (loại trừ). Chỉ rút ngắn nên không tạo chồng lấn mới.</summary>
    public void End(DateOnly effectiveTo)
    {
        Guard.Against(effectiveTo <= EffectiveFrom || (EffectiveTo is { } current && effectiveTo >= current),
            HumanResourceErrors.AssignmentEndInvalid);
        EffectiveTo = effectiveTo;
    }
}

/// <summary>Quy tắc thuần cho tập phân công của một nhân viên.</summary>
public static class AssignmentRules
{
    /// <summary>BR-HR-01: phân công chính mới không được chồng lấn phân công chính khác. Kiêm nhiệm (không chính) được phép.</summary>
    public static void EnsureSinglePrimary(IEnumerable<EmployeeAssignment> existing, EmployeeAssignment candidate)
    {
        if (!candidate.IsPrimary) return;
        if (existing.Any(a => a.IsPrimary && !ReferenceEquals(a, candidate) && a.Period.Overlaps(candidate.Period)))
            throw new DomainException(HumanResourceErrors.PrimaryAssignmentOverlap);
    }
}
