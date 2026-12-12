using System.Linq.Expressions;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Documents.Application;

/// <summary>
/// Phạm vi văn bản theo quyền đã cấp (FR-IAM-004, FR-DOC-006, FR-DOC-007):
/// <list type="bullet">
/// <item>Company – mọi văn bản trong công ty.</item>
/// <item>Assigned_Record – đúng văn bản được giao (Scope_ID = Document_ID).</item>
/// <item>Self – văn bản do chính người dùng tạo.</item>
/// <item>Department – sổ 06 chưa có trường đơn vị trên Document nên chưa thấy văn bản nào (cần chủ nghiệp vụ bổ sung).</item>
/// </list>
/// Văn bản ngoài phạm vi trả 404 như không tồn tại: tìm kiếm không lộ tên tài liệu ngoài quyền (FR-DOC-007).
/// </summary>
internal sealed class DocumentAccess(
    IDocumentsDbContext db,
    IPermissionService permissions,
    ICurrentUser currentUser,
    IServiceProvider services,
    DocumentPeople people)
{
    // Lấy danh sách bộ kiểm tra nguồn khi cần: chính DOC cũng đăng ký một bộ ("Document") phụ thuộc lớp này.
    private IEnumerable<IResourceAccessProvider> SourceProviders => services.GetServices<IResourceAccessProvider>();

    public async Task<IQueryable<Document>> VisibleAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.HasCompany()) return db.Documents;

        var records = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null)
            .Select(s => s.ScopeId!.Value).Distinct().ToList();
        Guid? self = scopes.HasSelf() ? currentUser.UserId : null;
        // Chốt 2026-11-14: phạm vi Department = văn bản do đơn vị quản lý (Document_Detail.Department_ID).
        var departments = scopes.DepartmentIds().Distinct().ToList();
        var byDepartment = db.DocumentDetails.Where(x => departments.Contains(x.DepartmentId)).Select(x => x.DocumentId);

        // Người được giao xử lý / được yêu cầu đọc (bản thân hoặc đơn vị chính) xem và tải được văn bản đó – không mở quyền sửa.
        List<Guid> involvedIds = [];
        if (permissionCode is DocumentPermissions.Read or DocumentPermissions.Download)
        {
            var (employee, department) = await people.MeAsync(cancellationToken);
            if (employee is not null || department is not null)
            {
                involvedIds = await db.DocumentAssignments
                    .Where(a => a.Status != DocumentAssignmentStatus.Cancelled
                                && ((employee != null && a.EmployeeId == employee) || (department != null && a.DepartmentId == department)))
                    .Select(a => a.DocumentId).ToListAsync(cancellationToken);
                involvedIds.AddRange(await db.DocumentReadRequirements
                    .Where(r => r.Status == DocumentReadRequirementStatus.Open
                                && ((employee != null && r.EmployeeId == employee) || (department != null && r.DepartmentId == department)))
                    .Select(r => r.DocumentId).ToListAsync(cancellationToken));
            }
        }

        Expression<Func<Document, bool>> predicate = d => records.Contains(d.Id) || (self != null && d.CreatedByUserId == self) || byDepartment.Contains(d.Id)
                                                          || involvedIds.Contains(d.Id);
        return db.Documents.Where(predicate);
    }

    /// <summary>Văn bản đã cho có nằm trong phạm vi của quyền không.</summary>
    public async Task<Document?> FindAsync(string permissionCode, Guid documentId, CancellationToken cancellationToken)
    {
        var document = await (await VisibleAsync(permissionCode, cancellationToken)).FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (document is null) await NoteOutOfScopeAsync(documentId, cancellationToken);
        return document;
    }

    /// <summary>
    /// LN-C17: văn bản không thấy trong phạm vi – nếu có thật (trong công ty) thì báo để pipeline ghi "Access_Denied" khi yêu cầu trả 404.
    /// Gọi khi đã biết văn bản không nằm trong phạm vi.
    /// </summary>
    public async Task NoteOutOfScopeAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (await db.Documents.AnyAsync(d => d.Id == documentId, cancellationToken))
            services.GetService<IScopeDenials>()?.OutOfScope(nameof(Document), documentId);
    }

    public IResourceAccessProvider? SourceProvider(string sourceType) =>
        SourceProviders.FirstOrDefault(p => string.Equals(p.ResourceType, sourceType, StringComparison.Ordinal));

    /// <summary>
    /// FR-DOC-006, BR-DOC-01: văn bản có liên kết hồ sơ nguồn thì người gọi phải xem được ít nhất một hồ sơ nguồn;
    /// loại nguồn chưa có bộ kiểm tra bị coi là không có quyền. Văn bản không liên kết chỉ cần quyền DOC.
    /// </summary>
    public async Task<bool> SourcesAllowAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var links = await db.DocumentLinks.AsNoTracking().Where(l => l.DocumentId == documentId)
            .Select(l => new { l.SourceType, l.SourceId }).ToListAsync(cancellationToken);
        if (links.Count == 0) return true;

        foreach (var link in links)
        {
            var provider = SourceProvider(link.SourceType);
            if (provider is not null && await provider.CanReadAsync(link.SourceId, cancellationToken)) return true;
        }
        return false;
    }
}
