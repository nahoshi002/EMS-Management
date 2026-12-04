using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Reports;

// API-HR-06 · thiết kế NAH mục HR (biến động nhân sự, cơ cấu theo phòng ban, hồ sơ thiếu), FR-HR-004, FR-SYS-008.
// Chưa làm: hợp đồng sắp hết hạn (GĐ 3), phép còn lại (TIME, GĐ 2), nhánh 202 chạy nền.

/// <summary>
/// Báo cáo nhân sự: cơ cấu tại <paramref name="On"/> (mặc định hôm nay), biến động trong kỳ [<paramref name="From"/>, <paramref name="To"/>)
/// (mặc định tháng chứa ngày tham chiếu). <paramref name="DepartmentId"/> lọc một phòng ban. <paramref name="Export"/> = true khi xuất tệp.
/// </summary>
[RequirePermission(HumanResourcePermissions.Employee.Report)]
public sealed record GetHumanResourceReportQuery(DateOnly? From, DateOnly? To, DateOnly? On, Guid? DepartmentId, bool Export)
    : IQuery<HumanResourceReportDto>;

internal sealed class GetHumanResourceReportValidator : AbstractValidator<GetHumanResourceReportQuery>
{
    public GetHumanResourceReportValidator()
    {
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From.HasValue && x.To.HasValue).WithMessage(_ => Texts.T("Đến ngày phải sau từ ngày."));
        RuleFor(x => x).Must(x => x.From.HasValue == x.To.HasValue).WithName("From").WithMessage(_ => Texts.T("Nhập đủ cả từ ngày và đến ngày."));
    }
}

internal sealed class GetHumanResourceReportHandler(
    IHumanResourceDbContext db,
    EmployeeAccess access,
    HeadcountCalculator headcount,
    IOrganizationModuleApi organization,
    TimeProvider clock) : IQueryHandler<GetHumanResourceReportQuery, HumanResourceReportDto>
{
    public async Task<Result<HumanResourceReportDto>> Handle(GetHumanResourceReportQuery query, CancellationToken cancellationToken)
    {
        var on = query.On ?? clock.GetLocalToday();
        var from = query.From ?? new DateOnly(on.Year, on.Month, 1);
        var to = query.To ?? from.AddMonths(1);

        // FR-SYS-008: mọi số liệu trên tập nhân viên người xem được thấy (HR.Employee.Read).
        var visible = await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken);

        // Cơ cấu tại ngày – hồ sơ đã phát hành.
        var placements = await headcount.PlacementsAsync(on, cancellationToken);
        if (query.DepartmentId is { } only) placements = placements.Where(p => p.DepartmentId == only).ToList();
        var structure = HeadcountCalculator.Summarize(on, placements);

        // Biến động trong kỳ – hồ sơ đã từng phát hành (Active/Inactive); bản nháp chưa là biến động thật.
        var published = visible.Where(e => e.Status != EmployeeStatus.Draft).Select(e => e.Id);
        var assignments = await db.EmployeeAssignments.AsNoTracking()
            .Where(a => published.Contains(a.EmployeeId)
                        && ((a.EffectiveFrom >= from && a.EffectiveFrom < to) || (a.EffectiveTo >= from && a.EffectiveTo < to)))
            .Select(a => new { a.EmployeeId, a.DepartmentId, a.IsPrimary, a.EffectiveFrom, a.EffectiveTo })
            .ToListAsync(cancellationToken);

        var started = assignments.Where(a => a.EffectiveFrom >= from && a.EffectiveFrom < to).ToList();
        var ended = assignments.Where(a => a.EffectiveTo is { } t && t >= from && t < to).ToList();
        // Điều chuyển: phân công chính kết thúc ở đơn vị A và phân công chính mới ở đơn vị B bắt đầu đúng ngày đó (FR-HR-004).
        var transfers = (from s in started.Where(a => a.IsPrimary)
                         from e in ended.Where(a => a.IsPrimary)
                         where s.EmployeeId == e.EmployeeId && e.EffectiveTo == s.EffectiveFrom && s.DepartmentId != e.DepartmentId
                         select (In: s.DepartmentId, Out: e.DepartmentId, s.EmployeeId, Day: s.EffectiveFrom)).ToList();

        var departmentIds = structure.Departments.Select(d => d.DepartmentId)
            .Concat(started.Select(a => a.DepartmentId)).Concat(ended.Select(a => a.DepartmentId))
            .Where(id => query.DepartmentId is null || id == query.DepartmentId)
            .Distinct().ToList();
        var names = await organization.GetDepartmentsAsync(departmentIds, cancellationToken);

        var rows = departmentIds.Select(id =>
        {
            var people = structure.Departments.FirstOrDefault(d => d.DepartmentId == id);
            var transfersIn = transfers.Count(t => t.In == id);
            var transfersOut = transfers.Count(t => t.Out == id);
            var info = names.GetValueOrDefault(id);
            return new HrDepartmentReportRow(id, info?.Code, info?.Name,
                people?.PrimaryPeople ?? 0, people?.ConcurrentPeople ?? 0,
                started.Count(a => a.IsPrimary && a.DepartmentId == id) - transfersIn, transfersIn,
                ended.Count(a => a.IsPrimary && a.DepartmentId == id) - transfersOut, transfersOut,
                started.Count(a => !a.IsPrimary && a.DepartmentId == id), ended.Count(a => !a.IsPrimary && a.DepartmentId == id));
        }).OrderBy(r => r.Code).ToList();

        var incomplete = await IncompleteAsync(visible, on, cancellationToken);
        var totals = new HumanResourceReportTotals(structure.DistinctPeople, structure.PrimaryAssignments, structure.ConcurrentAssignments,
            rows.Sum(r => r.NewPrimary + r.TransfersIn + r.PrimaryEnded + r.ConcurrentStarted + r.ConcurrentEnded), incomplete.Count);

        if (query.Export)
        {
            db.RecordAccess("Employee_Report", query.DepartmentId, "Export", new { from, to, on, departmentId = query.DepartmentId });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new HumanResourceReportDto(from, to, on, totals, rows, incomplete);
    }

    /// <summary>Hồ sơ nháp (chưa phát hành) và hồ sơ đang hoạt động không có phân công chính tại ngày.</summary>
    private async Task<List<IncompleteProfileRow>> IncompleteAsync(IQueryable<Employee> visible, DateOnly on, CancellationToken cancellationToken)
    {
        var assignments = db.EmployeeAssignments;
        var rows = await visible.AsNoTracking()
            .Where(e => e.Status == EmployeeStatus.Draft
                        || (e.Status == EmployeeStatus.Active && !assignments.Any(a => a.EmployeeId == e.Id && a.IsPrimary
                                                                                        && a.EffectiveFrom <= on
                                                                                        && (a.EffectiveTo == null || a.EffectiveTo > on))))
            .OrderBy(e => e.Code)
            .Select(e => new { e.Id, e.Code, e.Name, e.Status })
            .ToListAsync(cancellationToken);

        return rows.Select(e => new IncompleteProfileRow(e.Id, e.Code, e.Name, e.Status.ToString(),
            e.Status == EmployeeStatus.Draft
                ? ["Chưa phát hành – cần trình duyệt (FR-HR-001)"]
                : ["Không có phân công chính tại ngày tham chiếu"])).ToList();
    }
}

/// <summary>Xuất CSV (UTF-8 có BOM): phần phòng ban hoặc phần hồ sơ thiếu.</summary>
public static class HumanResourceReportCsv
{
    public static byte[] Write(HumanResourceReportDto report, bool incompleteSection)
    {
        if (incompleteSection)
            return Csv.Write(new[] { new[] { "Employee_Code", "Employee_Name", "Employee_Status", "Ly_Do" } }
                .Concat(report.IncompleteProfiles.Select(p => new[] { p.Code, p.Name, p.Status, string.Join("; ", p.Reasons) })));

        var period = $"{report.From:yyyy-MM-dd}..{report.To:yyyy-MM-dd}";
        return Csv.Write(new[]
            {
                new[] { "Ky", "Ngay_Tham_Chieu", "Department_Code", "Department_Name", "So_Nguoi_Cong_Tac_Chinh", "So_Nguoi_Kiem_Nhiem",
                    "Phan_Cong_Chinh_Moi", "Dieu_Chuyen_Den", "Phan_Cong_Chinh_Ket_Thuc", "Dieu_Chuyen_Di", "Kiem_Nhiem_Bat_Dau", "Kiem_Nhiem_Ket_Thuc" },
            }
            .Concat(report.Departments.Select(d => new[]
            {
                period, report.On.ToString("yyyy-MM-dd"), d.Code, d.Name, d.PrimaryPeople.ToString(), d.ConcurrentPeople.ToString(),
                d.NewPrimary.ToString(), d.TransfersIn.ToString(), d.PrimaryEnded.ToString(), d.TransfersOut.ToString(),
                d.ConcurrentStarted.ToString(), d.ConcurrentEnded.ToString(),
            })));
    }
}
