using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Instances;

// API-SYS-06 · FR-SYS-008 (tổng hợp theo công ty, đơn vị, kỳ, trạng thái; tổng chỉ gồm dữ liệu trong quyền; xem chi tiết đến nguồn),
// tài liệu 04 "Hàng đợi … người xử lý xem SLA" (chưa có SLA trong sổ 06 – dùng số ngày chờ).
// Chưa làm: nhánh 202 chạy nền (sổ 06 chưa có bảng công việc nền).

[RequirePermission(PlatformPermissions.Instance.Report)]
public sealed record GetWorkflowReportQuery(DateOnly? From, DateOnly? To, string? ResourceType, bool Export) : IQuery<WorkflowReportDto>;

internal sealed class GetWorkflowReportValidator : AbstractValidator<GetWorkflowReportQuery>
{
    public GetWorkflowReportValidator()
    {
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From.HasValue && x.To.HasValue).WithMessage(_ => Texts.T("Đến ngày phải sau từ ngày."));
        RuleFor(x => x).Must(x => x.From.HasValue == x.To.HasValue).WithName("From").WithMessage(_ => Texts.T("Nhập đủ cả từ ngày và đến ngày."));
    }
}

internal sealed class GetWorkflowReportHandler(
    IPlatformDbContext db,
    InstanceAccess access,
    ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource,
    IOrganizationModuleApi organization,
    TimeProvider clock) : IQueryHandler<GetWorkflowReportQuery, WorkflowReportDto>
{
    private static readonly WorkflowInstanceStatus[] Finished =
        [WorkflowInstanceStatus.Approved, WorkflowInstanceStatus.Rejected, WorkflowInstanceStatus.Needs_Revision, WorkflowInstanceStatus.Cancelled];

    public async Task<Result<WorkflowReportDto>> Handle(GetWorkflowReportQuery query, CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var from = query.From ?? new DateOnly(today.Year, today.Month, 1);
        var to = query.To ?? from.AddMonths(1);
        var fromUtc = EmsTime.StartOfLocalDayUtc(from);
        var toUtc = EmsTime.StartOfLocalDayUtc(to);
        var resourceType = string.IsNullOrWhiteSpace(query.ResourceType) ? null : query.ResourceType.Trim();

        // FR-SYS-008: chỉ quy trình trong phạm vi xem của người lập báo cáo.
        var visible = (await access.VisibleAsync(PlatformPermissions.Instance.Read, cancellationToken)).AsNoTracking()
            .Where(i => resourceType == null || i.ResourceType == resourceType);

        var inPeriod = await visible.Where(i => i.CreatedAt >= fromUtc && i.CreatedAt < toUtc)
            .Select(i => new { i.Id, i.ResourceType, i.Status, i.CreatedAt, i.UpdatedAt, i.CreatedByUserId })
            .ToListAsync(cancellationToken);

        var statuses = inPeriod.GroupBy(i => (i.ResourceType, i.Status))
            .Select(g => new WorkflowStatusCountDto(g.Key.ResourceType, g.Key.Status.ToString(), g.Count()))
            .OrderBy(s => s.ResourceType).ThenBy(s => s.Status).ToList();

        var durations = inPeriod.Where(i => Finished.Contains(i.Status) && i.UpdatedAt != null)
            .GroupBy(i => i.ResourceType)
            .Select(g => new WorkflowDurationDto(g.Key, g.Count(), Math.Round(g.Average(i => (i.UpdatedAt!.Value - i.CreatedAt).TotalHours), 1)))
            .OrderBy(d => d.ResourceType).ToList();

        // Đơn vị = nơi công tác chính của người trình tại ngày trình (FR-ORG-007 "quản lý trực tiếp theo ngày hiệu lực").
        // Nạp một lần: nhân viên của người trình + phân công chính trong kỳ (trước đây 2 truy vấn mỗi (người trình, ngày)).
        var unitOf = new Dictionary<(Guid User, DateOnly Day), Guid?>();
        var keys = inPeriod.Where(i => i.CreatedByUserId != null)
            .Select(i => (User: i.CreatedByUserId!.Value, Day: EmsTime.ToLocalDate(i.CreatedAt))).Distinct().ToList();
        if (keys.Count > 0)
        {
            var employeeOf = (await security.GetUserSummariesAsync(keys.Select(k => k.User).Distinct().ToList(), cancellationToken))
                .Where(u => u.EmployeeId != null).ToDictionary(u => u.UserId, u => u.EmployeeId!.Value);
            var timeline = await humanResource.GetPrimaryPlacementTimelineAsync(employeeOf.Values.Distinct().ToList(),
                keys.Min(k => k.Day), keys.Max(k => k.Day), cancellationToken);
            foreach (var key in keys)
                unitOf[key] = employeeOf.TryGetValue(key.User, out var employee) ? timeline.At(employee, key.Day)?.DepartmentId : null;
        }
        Guid? UnitOf(Guid? user, DateTimeOffset createdAt) =>
            user is null ? null : unitOf.GetValueOrDefault((user.Value, EmsTime.ToLocalDate(createdAt)));

        var unitRows = inPeriod.GroupBy(i => UnitOf(i.CreatedByUserId, i.CreatedAt)).ToList();
        var names = await organization.GetDepartmentsAsync(
            unitRows.Where(g => g.Key != null).Select(g => g.Key!.Value).ToList(), cancellationToken);
        var units = unitRows.Select(g =>
        {
            var info = g.Key is { } id ? names.GetValueOrDefault(id) : null;
            return new WorkflowUnitRowDto(g.Key, info?.Code, info?.Name, g.Count(),
                g.Count(i => WorkflowInstance.Running.Contains(i.Status)),
                g.Count(i => i.Status == WorkflowInstanceStatus.Approved),
                g.Count(i => i.Status is WorkflowInstanceStatus.Rejected or WorkflowInstanceStatus.Needs_Revision),
                g.Count(i => i.Status == WorkflowInstanceStatus.Cancelled));
        }).OrderBy(u => u.DepartmentCode ?? "~").ToList();

        // Hàng chờ hiện tại: bước đang chờ quyết định của quy trình đang duyệt (không giới hạn theo kỳ).
        var now = clock.GetUtcNow();
        var pending = await (from t in db.WorkflowTasks.AsNoTracking()
                             join i in visible on t.WorkflowInstanceId equals i.Id
                             where t.Status == WorkflowTaskStatus.Pending && i.Status == WorkflowInstanceStatus.In_Review
                             select new { i.ResourceType, t.StepCode, t.AssignedUserId, Since = t.UpdatedAt ?? t.CreatedAt })
            .ToListAsync(cancellationToken);
        var queue = pending.GroupBy(p => (p.ResourceType, p.StepCode, p.AssignedUserId))
            .Select(g => new WorkflowQueueRowDto(g.Key.ResourceType, g.Key.StepCode, g.Key.AssignedUserId, g.Count(),
                (int)Math.Floor((now - g.Min(p => p.Since)).TotalDays)))
            .OrderByDescending(q => q.OldestPendingDays).ToList();

        // FR-SYS-004: quy trình đang giữ chờ vì thiếu người duyệt.
        var held = await visible.Where(i => i.Status == WorkflowInstanceStatus.Submitted).OrderBy(i => i.CreatedAt)
            .Select(i => i.Id).ToListAsync(cancellationToken);

        if (query.Export)
        {
            db.RecordAccess("Workflow_Report", null, "Export", new { from, to, resourceType });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new WorkflowReportDto(from, to, inPeriod.Count, statuses, durations, units, queue, held);
    }
}

/// <summary>Xuất CSV: phần tổng hợp theo loại × trạng thái (mặc định), theo đơn vị, hoặc hàng chờ.</summary>
public static class WorkflowReportCsv
{
    public static byte[] Write(WorkflowReportDto report, string? section)
    {
        var period = $"{report.From:yyyy-MM-dd}..{report.To:yyyy-MM-dd}";
        return section?.ToLowerInvariant() switch
        {
            "units" => Csv.Write(new[] { new[] { "Ky", "Department_Code", "Department_Name", "Tong", "Dang_Chay", "Duyet", "Tu_Choi_Tra_Lai", "Huy" } }
                .Concat(report.Units.Select(u => new[]
                {
                    period, u.DepartmentCode ?? "(không xác định)", u.DepartmentName, u.Total.ToString(), u.Running.ToString(),
                    u.Approved.ToString(), u.RejectedOrReturned.ToString(), u.Cancelled.ToString(),
                }))),
            "queue" => Csv.Write(new[] { new[] { "Resource_Type", "Step_Code", "Assigned_User_ID", "Dang_Cho", "So_Ngay_Cho_Lau_Nhat" } }
                .Concat(report.Queue.Select(q => new[]
                    { q.ResourceType, q.StepCode, q.AssignedUserId.ToString(), q.Pending.ToString(), q.OldestPendingDays.ToString() }))),
            _ => Csv.Write(new[] { new[] { "Ky", "Resource_Type", "Workflow_Instance_Status", "So_Luong" } }
                .Concat(report.Statuses.Select(s => new[] { period, s.ResourceType, s.Status, s.Count.ToString() }))),
        };
    }
}
