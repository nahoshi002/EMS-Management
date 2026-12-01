using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Documents.Application.Documents;

/// <summary>Cấu hình "Documents:Retention".</summary>
public sealed class DocumentRetentionOptions
{
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 60;
}

/// <summary>
/// Hết hạn lưu (FR-DOC-007, chốt 2026-11-14): văn bản có hạn lưu ≤ hôm nay và chưa lưu trữ → Worker chuyển Lưu trữ và thông báo người có phân công chính tại đơn vị
/// quản lý. Loại lưu vĩnh viễn (không thời hạn) không có hạn lưu nên không bao giờ tự lưu trữ – còn hiệu lực tới khi được đánh dấu hết hiệu lực.
/// </summary>
public sealed class RetentionArchiver(IDocumentsDbContext db, DocumentPeople people, INotificationPublisher notifications, ILogger<RetentionArchiver> logger)
{
    public const int BatchSize = 200;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var today = people.Today;
        var due = await (from x in db.DocumentDetails // theo dõi Document để lưu trạng thái
                         join d in db.Documents on x.DocumentId equals d.Id
                         where x.RetentionUntil != null && x.RetentionUntil <= today && d.Status != DocumentStatus.Archived
                         orderby x.RetentionUntil
                         select new { Document = d, x.DepartmentId, x.RetentionUntil }).Take(BatchSize).ToListAsync(cancellationToken);
        if (due.Count == 0) return 0;
        foreach (var item in due) item.Document.ArchiveForRetention();
        await db.SaveChangesAsync(cancellationToken);

        foreach (var group in due.GroupBy(x => x.DepartmentId))
        {
            var users = await people.UsersAsync([], [group.Key], cancellationToken);
            if (users.Count == 0) continue;
            foreach (var item in group)
                await notifications.PublishAsync(NotificationRequest.Localized(users, "Document", item.Document.Id,
                    () => Texts.F("Văn bản {0} – {1} hết hạn lưu ({2:dd/MM/yyyy}), đã chuyển lưu trữ", item.Document.Code, item.Document.Name, item.RetentionUntil),
                    $"DOC_RETENTION:{item.Document.Id:N}"), cancellationToken);
        }
        logger.LogInformation("Hết hạn lưu: đã chuyển lưu trữ {Count} văn bản.", due.Count);
        return due.Count;
    }
}

// ---------- Báo cáo văn bản (API-DOC-06) ----------

/// <summary>Kỳ [From, To] theo ngày văn bản (văn bản chưa có ngày: ngày tạo), trong phạm vi quyền báo cáo; lọc tùy chọn theo đơn vị quản lý.</summary>
[RequirePermission(DocumentPermissions.ReportRead)]
public sealed record GetDocumentReportQuery(DateOnly From, DateOnly To, Guid? DepartmentId) : IQuery<DocumentReportDto>;

internal sealed class GetDocumentReportValidator : AbstractValidator<GetDocumentReportQuery>
{
    public GetDocumentReportValidator() => RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("To phải không trước From."));
}

internal sealed class DocumentReportHandler(IDocumentsDbContext db, DocumentAccess access, DocumentPeople people, TimeProvider clock)
    : IQueryHandler<GetDocumentReportQuery, DocumentReportDto>
{
    public async Task<Result<DocumentReportDto>> Handle(GetDocumentReportQuery query, CancellationToken cancellationToken)
    {
        var today = people.Today;
        var fromAt = EmsTime.StartOfLocalDayUtc(query.From);
        var toAt = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var rows = await (from d in await access.VisibleAsync(DocumentPermissions.ReportRead, cancellationToken)
                          join x in db.DocumentDetails on d.Id equals x.DocumentId into details
                          from x in details.DefaultIfEmpty()
                          where x != null && x.DocumentDate != null
                              ? x.DocumentDate >= query.From && x.DocumentDate <= query.To
                              : d.CreatedAt >= fromAt && d.CreatedAt < toAt
                          select new { d.Id, d.Status, Detail = x }).AsNoTracking().ToListAsync(cancellationToken);
        if (query.DepartmentId is { } only) rows = rows.Where(r => r.Detail != null && r.Detail.DepartmentId == only).ToList();
        var ids = rows.Select(r => r.Id).ToList();

        var departments = await people.DepartmentNamesAsync(rows.Where(r => r.Detail != null).Select(r => r.Detail!.DepartmentId).Distinct().ToList(), cancellationToken);
        var typeIds = rows.Where(r => r.Detail != null).Select(r => r.Detail!.DocumentTypeId).Distinct().ToList();
        var types = await db.DocumentTypes.AsNoTracking().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);

        var assignments = await db.DocumentAssignments.AsNoTracking().Where(a => ids.Contains(a.DocumentId) && a.Status != DocumentAssignmentStatus.Cancelled)
            .ToListAsync(cancellationToken);
        var doneOnTime = assignments.Count(a => a.Status == DocumentAssignmentStatus.Done
                                               && (a.DueDate is null || (a.CompletedAt is { } at && EmsTime.ToLocalDate(at) <= a.DueDate)));

        var requirements = await db.DocumentReadRequirements.AsNoTracking()
            .Where(r => ids.Contains(r.DocumentId) && r.Status == DocumentReadRequirementStatus.Open).ToListAsync(cancellationToken);
        var versionIds = requirements.Select(r => r.DocumentVersionId).Distinct().ToList();
        var reads = (await db.DocumentReads.AsNoTracking().Where(r => versionIds.Contains(r.DocumentVersionId)).Select(r => new { r.DocumentVersionId, r.UserId })
            .ToListAsync(cancellationToken)).Select(r => (r.DocumentVersionId, r.UserId)).ToHashSet();
        int required = 0, read = 0;
        foreach (var r in requirements)
        {
            var users = await people.UsersAsync(r.EmployeeId is { } e ? [e] : [], r.DepartmentId is { } d ? [d] : [], cancellationToken);
            required += users.Count;
            read += users.Count(u => reads.Contains((r.DocumentVersionId, u)));
        }

        static IReadOnlyList<DocumentReportCountDto> Count<T>(IEnumerable<T> keys, Func<T, string> name) =>
            keys.GroupBy(k => k).Select(g => new DocumentReportCountDto(name(g.Key), g.Count())).OrderByDescending(x => x.Count).ThenBy(x => x.Name).ToList();

        var classified = rows.Where(r => r.Detail != null).ToList();
        return new DocumentReportDto(query.From, query.To, clock.GetUtcNow(),
            "Văn bản trong phạm vi quyền báo cáo có ngày văn bản trong kỳ (văn bản chưa có ngày: ngày tạo)"
            + (query.DepartmentId is null ? "" : ", đơn vị quản lý đã chọn") + ". Giao xử lý và yêu cầu đọc tính trên các văn bản này; đơn vị = người có phân công chính hôm nay.",
            rows.Count, rows.Count - classified.Count,
            Count(classified.Select(r => r.Detail!.DepartmentId), id => departments.GetValueOrDefault(id) ?? id.ToString()),
            Count(classified.Select(r => r.Detail!.DocumentTypeId), id => types.GetValueOrDefault(id) ?? id.ToString()),
            Count(classified.Select(r => r.Detail!.Direction), d => d.ToString()),
            Count(rows.Select(r => r.Status), s => s.ToString()),
            Count(classified.Select(r => r.Detail!.Urgency), u => u.ToString()),
            assignments.Count, assignments.Count(a => a.Status == DocumentAssignmentStatus.Done), doneOnTime, assignments.Count(a => a.IsOverdue(today)),
            requirements.Count, required, read,
            classified.Count(r => r.Detail!.RetentionUntil is { } until && until <= today && r.Status != DocumentStatus.Archived));
    }
}
