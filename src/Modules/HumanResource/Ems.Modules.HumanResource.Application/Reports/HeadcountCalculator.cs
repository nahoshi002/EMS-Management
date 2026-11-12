using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Reports;

/// <summary>
/// Đếm nhân sự tại một ngày trên tập nhân viên người gọi được xem (FR-SYS-008 "tổng chỉ gồm dữ liệu nằm trong quyền").
/// Chỉ hồ sơ đã phát hành (Active): hồ sơ nháp chưa được duyệt, hồ sơ ngừng không còn công tác.
/// </summary>
internal sealed class HeadcountCalculator(IHumanResourceDbContext db, EmployeeAccess access)
{
    public sealed record Placement(Guid EmployeeId, Guid DepartmentId, Guid PositionId, bool IsPrimary);

    /// <summary>Phân công còn hiệu lực tại <paramref name="on"/> ([From, To)) của nhân viên Active trong phạm vi HR.Employee.Read.</summary>
    public async Task<List<Placement>> PlacementsAsync(DateOnly on, CancellationToken cancellationToken)
    {
        var visible = (await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken))
            .Where(e => e.Status == EmployeeStatus.Active).Select(e => e.Id);
        return await db.EmployeeAssignments.AsNoTracking()
            .Where(a => visible.Contains(a.EmployeeId) && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on))
            .Select(a => new Placement(a.EmployeeId, a.DepartmentId, a.PositionId, a.IsPrimary))
            .ToListAsync(cancellationToken);
    }

    public static HeadcountSnapshot Summarize(DateOnly on, IReadOnlyCollection<Placement> placements) => new(
        on,
        placements.GroupBy(p => p.DepartmentId)
            .Select(g => new DepartmentHeadcount(g.Key,
                g.Where(p => p.IsPrimary).Select(p => p.EmployeeId).Distinct().Count(),
                g.Where(p => !p.IsPrimary).Select(p => p.EmployeeId).Distinct().Count()))
            .ToList(),
        placements.GroupBy(p => (p.DepartmentId, p.PositionId))
            .Select(g => new PositionHeadcount(g.Key.DepartmentId, g.Key.PositionId, g.Select(p => p.EmployeeId).Distinct().Count()))
            .ToList(),
        placements.Select(p => p.EmployeeId).Distinct().Count(),
        placements.Count(p => p.IsPrimary),
        placements.Count(p => !p.IsPrimary));
}
