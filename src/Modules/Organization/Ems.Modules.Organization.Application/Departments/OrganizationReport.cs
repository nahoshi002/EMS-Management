using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Departments;

// API-ORG-06 · FR-ORG-008 (lọc theo đơn vị và thời điểm; số người và số vị trí trình bày riêng), FR-ORG-004 (định biên so với
// người đang giữ tại cùng ngày), thiết kế NAH mục ORG (sơ đồ, nhân sự theo đơn vị, thiếu người phụ trách), FR-SYS-008.
// Chưa làm: lịch sử thay đổi cơ cấu; định biên theo thời kỳ (sổ 06 chỉ có Position_Headcount hiện hành); nhánh 202 chạy nền.

/// <summary>
/// Báo cáo tổ chức tại ngày <paramref name="On"/> (mặc định hôm nay), có thể giới hạn vào cây con của <paramref name="DepartmentId"/>.
/// <paramref name="Export"/> = true khi xuất tệp – được ghi Audit_Log (FR-SYS-007).
/// </summary>
[RequirePermission(OrganizationPermissions.Department.Report)]
public sealed record GetOrganizationReportQuery(DateOnly? On, Guid? DepartmentId, bool Export) : IQuery<OrganizationReportDto>;

internal sealed class GetOrganizationReportHandler(
    IOrganizationDbContext db,
    IHumanResourceModuleApi humanResource,
    TimeProvider clock) : IQueryHandler<GetOrganizationReportQuery, OrganizationReportDto>
{
    public async Task<Result<OrganizationReportDto>> Handle(GetOrganizationReportQuery query, CancellationToken cancellationToken)
    {
        var on = query.On ?? clock.GetLocalToday();

        // Đơn vị đã thành lập có hiệu lực tại ngày (phương án chưa duyệt không thuộc cơ cấu; đơn vị đã ngừng vẫn hiện ở ngày quá khứ).
        var departments = await db.Departments.AsNoTracking()
            .Where(d => d.Status != OrganizationStatus.Draft && d.EffectiveFrom <= on && (d.EffectiveTo == null || d.EffectiveTo > on))
            .OrderBy(d => d.Code)
            .ToListAsync(cancellationToken);

        var parentOf = departments.ToDictionary(d => d.Id, d => d.ParentDepartmentId);
        if (query.DepartmentId is { } root)
        {
            if (!parentOf.ContainsKey(root)) return Ems.BuildingBlocks.Application.Errors.CommonErrors.NotFound("Department");
            departments = departments.Where(d => IsInSubtree(d.Id, root, parentOf)).ToList();
        }

        var ids = departments.Select(d => d.Id).ToList();
        var positions = await db.Positions.AsNoTracking().Where(p => ids.Contains(p.DepartmentId)).OrderBy(p => p.Code).ToListAsync(cancellationToken);

        // FR-SYS-008: số người chỉ gồm nhân viên người xem được thấy (HR.Employee.Read); không có quyền → null.
        var headcount = await humanResource.GetHeadcountAsync(on, ids, cancellationToken);
        var byDepartment = headcount?.Departments.ToDictionary(h => h.DepartmentId);
        var byPosition = headcount?.Positions.ToDictionary(h => (h.DepartmentId, h.PositionId), h => h.Holders);

        var rows = departments.Select(d =>
        {
            var people = byDepartment?.GetValueOrDefault(d.Id);
            var positionRows = positions.Where(p => p.DepartmentId == d.Id && (p.Status == OrganizationStatus.Active
                                                                               || (byPosition?.ContainsKey((d.Id, p.Id)) ?? false)))
                .Select(p =>
                {
                    int? holders = byPosition is null ? null : byPosition.GetValueOrDefault((d.Id, p.Id));
                    return new PositionReportRow(p.Id, p.Code, p.Name, p.Status.ToString(), p.Headcount, holders, holders - p.Headcount);
                })
                .ToList();
            return new DepartmentReportRow(d.Id, d.Code, d.Name, d.ParentDepartmentId, LevelOf(d.Id, parentOf), d.Status.ToString(),
                d.ManagerEmployeeId, d.ManagerEmployeeId is null,
                byDepartment is null ? null : people?.PrimaryPeople ?? 0,
                byDepartment is null ? null : people?.ConcurrentPeople ?? 0,
                positionRows);
        }).ToList();

        // Số người (mỗi người một lần) và số vị trí đang được giữ, đếm trên đúng tập đơn vị của báo cáo (FR-ORG-008).
        var totals = new OrganizationReportTotals(
            rows.Count,
            rows.Sum(r => r.Positions.Count),
            rows.Sum(r => r.Positions.Sum(p => p.Headcount)),
            rows.Count(r => r.MissingManager),
            headcount?.DistinctPeople,
            headcount?.PrimaryAssignments,
            headcount?.ConcurrentAssignments);
        var inScope = headcount is not null;

        if (query.Export)
        {
            db.RecordAccess("Department_Report", query.DepartmentId, "Export", new { on, departmentId = query.DepartmentId });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new OrganizationReportDto(on, inScope, totals, rows);
    }

    private static bool IsInSubtree(Guid id, Guid root, IReadOnlyDictionary<Guid, Guid?> parentOf)
    {
        var seen = new HashSet<Guid>();
        for (Guid? current = id; current is { } c && seen.Add(c); current = parentOf.GetValueOrDefault(c))
            if (c == root) return true;
        return false;
    }

    private static int LevelOf(Guid id, IReadOnlyDictionary<Guid, Guid?> parentOf)
    {
        var level = 0;
        var seen = new HashSet<Guid> { id };
        for (var parent = parentOf.GetValueOrDefault(id); parent is { } p && parentOf.ContainsKey(p) && seen.Add(p); parent = parentOf.GetValueOrDefault(p))
            level++;
        return level;
    }
}

/// <summary>Xuất CSV (UTF-8 có BOM): mỗi dòng một vị trí của một đơn vị; đơn vị chưa có vị trí vẫn có một dòng.</summary>
public static class OrganizationReportCsv
{
    public static byte[] Write(OrganizationReportDto report)
    {
        var rows = new List<IEnumerable<string?>>
        {
            new[] { "Ngay_Tham_Chieu", "Department_Code", "Department_Name", "Cap", "Department_Status", "Thieu_Nguoi_Phu_Trach",
                "So_Nguoi_Cong_Tac_Chinh", "So_Nguoi_Kiem_Nhiem", "Position_Code", "Position_Name", "Dinh_Bien", "Dang_Giu", "Chenh_Lech" },
        };
        foreach (var d in report.Departments)
        {
            var common = new[] { report.On.ToString("yyyy-MM-dd"), d.Code, d.Name, d.Level.ToString(), d.Status, d.MissingManager ? "Có" : "Không",
                d.PrimaryPeople?.ToString(), d.ConcurrentPeople?.ToString() };
            if (d.Positions.Count == 0) rows.Add(common.Concat(new string?[] { null, null, null, null, null }));
            foreach (var p in d.Positions)
                rows.Add(common.Concat(new[] { p.Code, p.Name, p.Headcount.ToString(), p.Holders?.ToString(), p.Gap?.ToString() }));
        }
        return Csv.Write(rows);
    }
}
