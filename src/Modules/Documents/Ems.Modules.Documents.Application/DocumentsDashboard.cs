using Ems.BuildingBlocks.Application.Dashboard;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application;

/// <summary>
/// Trang tổng quan – DOC (trong phạm vi văn bản được xem): văn bản đã soát/ký chưa phát hành, đến hạn lưu (FR-DOC-007), việc giao xử lý quá hạn (người có quyền
/// giao). Của tôi: văn bản được giao xử lý, văn bản cần xác nhận đã đọc (chốt 2026-11-14).
/// </summary>
internal sealed class DocumentsDashboard(IDocumentsDbContext db, IPermissionService permissions, DocumentAccess access, DocumentPeople people, ISender sender,
    TimeProvider clock)
    : IDashboardContributor
{
    public string Module => "DOC";

    public async Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken)
    {
        var widgets = new List<DashboardWidgetDto>();
        // Đếm ngay trong SQL (cùng điều kiện với ListMyAssignmentsQuery) – không nạp danh sách việc kèm tên văn bản chỉ để đếm.
        var (employee, department) = await people.MeAsync(cancellationToken);
        if (employee is not null || department is not null)
        {
            var since = clock.GetUtcNow().AddDays(-30);
            var day = people.Today;
            var mine = await db.DocumentAssignments.AsNoTracking()
                .Where(a => (employee != null && a.EmployeeId == employee) || (department != null && a.DepartmentId == department))
                .Where(a => a.Status == DocumentAssignmentStatus.Open || (a.Status == DocumentAssignmentStatus.Done && a.CompletedAt >= since))
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Open = g.Count(a => a.Status == DocumentAssignmentStatus.Open),
                    Overdue = g.Count(a => a.Status == DocumentAssignmentStatus.Open && a.DueDate != null && a.DueDate < day),
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (mine is not null)
                widgets.Add(new("DOC.My_Assignments", "Me", mine.Open, mine.Overdue > 0 ? DashboardSeverity.Danger : DashboardSeverity.When(mine.Open), "/doc/my"));
        }
        var myReads = await sender.Send(new ListMyReadsQuery(), cancellationToken);
        if (myReads.IsSuccess && myReads.Value.Count > 0)
            widgets.Add(new("DOC.My_Reads", "Me", myReads.Value.Count, DashboardSeverity.Warning, "/doc/my"));

        if (!await permissions.HasPermissionAsync(DocumentPermissions.Read, cancellationToken)) return widgets;
        var visible = (await access.VisibleAsync(DocumentPermissions.Read, cancellationToken)).AsNoTracking();
        var waiting = await visible.CountAsync(d => d.Status == DocumentStatus.Reviewed || d.Status == DocumentStatus.Signed, cancellationToken);
        widgets.Add(new("DOC.Documents_Unpublished", "Document", waiting, DashboardSeverity.When(waiting, DashboardSeverity.Info), "/doc/documents?scope=unpublished"));

        var today = people.Today;
        var ids = visible.Where(d => d.Status != DocumentStatus.Archived).Select(d => d.Id);
        var retention = await db.DocumentDetails.AsNoTracking()
            .CountAsync(x => x.RetentionUntil != null && x.RetentionUntil <= today && ids.Contains(x.DocumentId), cancellationToken);
        widgets.Add(new("DOC.Retention_Due", "Document", retention, DashboardSeverity.When(retention, DashboardSeverity.Info), "/doc/documents?scope=retention"));

        if (await permissions.HasPermissionAsync(DocumentPermissions.AssignmentManage, cancellationToken))
        {
            var all = visible.Select(d => d.Id);
            var overdue = await db.DocumentAssignments.AsNoTracking()
                .CountAsync(a => a.Status == DocumentAssignmentStatus.Open && a.DueDate != null && a.DueDate < today && all.Contains(a.DocumentId), cancellationToken);
            widgets.Add(new("DOC.Assignments_Overdue", "Document", overdue, DashboardSeverity.When(overdue, DashboardSeverity.Danger), "/doc/documents?scope=assignmentsOverdue"));
        }
        return widgets;
    }
}
