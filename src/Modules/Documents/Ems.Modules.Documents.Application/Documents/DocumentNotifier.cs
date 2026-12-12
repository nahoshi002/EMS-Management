using Ems.Modules.Communication.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.SharedKernel.Localization;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application.Documents;

/// <summary>
/// Thông báo DOC do Worker tạo từ sự kiện Outbox (B4, rà soát luồng 2026-12-11): sự kiện ghi cùng giao dịch nghiệp vụ (SQ00), thông báo tạo sau – không mất khi
/// lưu thông báo lỗi (Outbox thử lại), không có thông báo mồ côi khi giao dịch nghiệp vụ lỗi. Khóa chống trùng giữ như trước nên chạy lại không báo hai lần.
/// <list type="bullet">
/// <item>Giao xử lý (FR-DOC-003): người / người có phân công chính tại đơn vị được giao.</item>
/// <item>Yêu cầu xác nhận đã đọc (FR-DOC-008): người phải đọc của yêu cầu còn mở.</item>
/// <item>Phát hành (LN-C15, AC08 "Giao xử lý hoặc xác nhận đã đọc"): người trong phạm vi phân phối – xem <see cref="PublishedAsync"/>.</item>
/// </list>
/// </summary>
public sealed class DocumentNotifier(IDocumentsDbContext db, DocumentPeople people, INotificationPublisher notifications)
{
    private const string SourceType = "Document";

    /// <summary>Việc giao còn mở → báo người/đơn vị được giao. Trả số thông báo mới.</summary>
    public async Task<int> AssignedAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var assignment = await db.DocumentAssignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == assignmentId, cancellationToken);
        if (assignment is null || assignment.Status != DocumentAssignmentStatus.Open) return 0;
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == assignment.DocumentId, cancellationToken);
        if (document is null) return 0;
        var users = await people.UsersAsync(assignment.EmployeeId is { } e ? [e] : [], assignment.DepartmentId is { } d ? [d] : [], cancellationToken);
        return users.Count == 0 ? 0
            : await notifications.PublishAsync(NotificationRequest.Localized(users, SourceType, document.Id,
                () => Texts.F("Được giao xử lý văn bản {0}: {1}", document.Code, document.Name), $"DOC_ASSIGN:{assignment.Id:N}"), cancellationToken);
    }

    /// <summary>Yêu cầu đọc còn mở → báo người phải đọc (khóa theo phiên bản: một người một thông báo cho một phiên bản).</summary>
    public async Task<int> ReadRequestedAsync(Guid requirementId, CancellationToken cancellationToken)
    {
        var requirement = await db.DocumentReadRequirements.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requirementId, cancellationToken);
        if (requirement is null || requirement.Status != DocumentReadRequirementStatus.Open) return 0;
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == requirement.DocumentId, cancellationToken);
        if (document is null) return 0;
        var users = await people.UsersAsync(requirement.EmployeeId is { } e ? [e] : [], requirement.DepartmentId is { } d ? [d] : [], cancellationToken);
        return users.Count == 0 ? 0
            : await notifications.PublishAsync(NotificationRequest.Localized(users, SourceType, document.Id,
                () => Texts.F("Đề nghị đọc và xác nhận văn bản {0}: {1}", document.Code, document.Name), $"DOC_READ:{requirement.DocumentVersionId:N}"),
                cancellationToken);
    }

    /// <summary>
    /// LN-C15 (chốt 2026-12-12): văn bản vừa phát hành → báo người trong phạm vi phân phối. Sổ 06 chưa có danh sách "nơi nhận", nên phạm vi phân phối =
    /// <list type="number">
    /// <item>người có phân công chính tại đơn vị quản lý văn bản (Document_Detail.Department_ID – cùng phạm vi Department của quyền xem văn bản);</item>
    /// <item>người/đơn vị đang được giao xử lý hoặc được yêu cầu đọc văn bản này;</item>
    /// <item>văn bản thay thế: người/đơn vị đang được giao xử lý hoặc yêu cầu đọc văn bản cũ (họ cần biết bản cũ đã bị thay thế).</item>
    /// </list>
    /// Văn bản không còn ở Đã phát hành khi Worker chạy → bỏ qua. Mở thông báo vẫn kiểm quyền xem hiện tại của người nhận (FR-EML-012).
    /// </summary>
    public async Task<int> PublishedAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (document is null || document.Status != DocumentStatus.Published) return 0;
        var detail = await db.DocumentDetails.AsNoTracking().FirstOrDefaultAsync(x => x.DocumentId == documentId, cancellationToken);
        List<Guid> documents = [documentId];
        if (detail?.ReplacesDocumentId is { } replaced) documents.Add(replaced);

        var assignments = await db.DocumentAssignments.AsNoTracking()
            .Where(a => documents.Contains(a.DocumentId) && a.Status == DocumentAssignmentStatus.Open)
            .Select(a => new { a.EmployeeId, a.DepartmentId }).ToListAsync(cancellationToken);
        var requirements = await db.DocumentReadRequirements.AsNoTracking()
            .Where(r => documents.Contains(r.DocumentId) && r.Status == DocumentReadRequirementStatus.Open)
            .Select(r => new { r.EmployeeId, r.DepartmentId }).ToListAsync(cancellationToken);
        var employees = assignments.Select(a => a.EmployeeId).Concat(requirements.Select(r => r.EmployeeId)).OfType<Guid>().Distinct().ToList();
        var departments = assignments.Select(a => a.DepartmentId).Concat(requirements.Select(r => r.DepartmentId)).OfType<Guid>().ToList();
        if (detail is not null) departments.Add(detail.DepartmentId);

        var users = await people.UsersAsync(employees, departments.Distinct(), cancellationToken);
        if (users.Count == 0) return 0;
        var old = detail?.ReplacesDocumentId is { } oldId
            ? await db.Documents.AsNoTracking().Where(d => d.Id == oldId).Select(d => d.Code).FirstOrDefaultAsync(cancellationToken)
            : null;
        return await notifications.PublishAsync(NotificationRequest.Localized(users, SourceType, document.Id,
            () => old is null
                ? Texts.F("Văn bản {0}: {1} đã phát hành", document.Code, document.Name)
                : Texts.F("Văn bản {0}: {1} đã phát hành, thay thế văn bản {2}", document.Code, document.Name, old),
            $"DOC_PUBLISHED:{document.Id:N}"), cancellationToken);
    }
}
