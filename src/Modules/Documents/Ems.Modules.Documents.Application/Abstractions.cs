using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Documents.Application;

public interface IDocumentsDbContext : IUnitOfWork
{
    DbSet<Document> Documents { get; }
    DbSet<DocumentVersion> DocumentVersions { get; }
    DbSet<DocumentLink> DocumentLinks { get; }
    DbSet<DocumentRead> DocumentReads { get; }
}

/// <summary>
/// Mã quyền DOC. Ma trận sổ 06: Văn thư "Xem tạo sửa trình", APP "Xem phục vụ duyệt", AUD "Chỉ xem", EMP "Xem".
/// Trình, ký, phát hành tách mã riêng (BR-WF-02); duyệt thuộc SYS Workflow (NV-02).
/// </summary>
public static class DocumentPermissions
{
    public const string Read = "DOC.Document.Read";
    public const string Create = "DOC.Document.Create";

    /// <summary>Sửa siêu dữ liệu, tải lên phiên bản tệp, thêm liên kết – chỉ khi còn nháp.</summary>
    public const string Update = "DOC.Document.Update";

    /// <summary>API-DOC-05 – Văn thư "Xem tạo sửa trình". Duyệt do người được giao trong SYS Workflow quyết (SYS.WorkflowTask.Decide).</summary>
    public const string Submit = "DOC.Document.Submit";

    public const string Sign = "DOC.Document.Sign";
    public const string Publish = "DOC.Document.Publish";

    /// <summary>Thay thế hoặc lưu trữ (AC08).</summary>
    public const string Archive = "DOC.Document.Archive";

    /// <summary>FR-DOC-006: tải tệp – cần thêm quyền ở hồ sơ nguồn liên kết.</summary>
    public const string Download = "DOC.Document.Download";

    /// <summary>FR-DOC-008: theo dõi ai đã xác nhận đọc phiên bản nào.</summary>
    public const string TrackRead = "DOC.DocumentRead.Read";
}

internal sealed class DocumentPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
    [
        PermissionDefinition.FromCode(DocumentPermissions.Read),
        PermissionDefinition.FromCode(DocumentPermissions.Create),
        PermissionDefinition.FromCode(DocumentPermissions.Update),
        PermissionDefinition.FromCode(DocumentPermissions.Submit),
        PermissionDefinition.FromCode(DocumentPermissions.Sign),
        PermissionDefinition.FromCode(DocumentPermissions.Publish),
        PermissionDefinition.FromCode(DocumentPermissions.Archive),
        PermissionDefinition.FromCode(DocumentPermissions.Download),
        PermissionDefinition.FromCode(DocumentPermissions.TrackRead),
    ];
}

/// <summary>
/// Kiểm soát loại tệp và dung lượng khi tiếp nhận (thiết kế NAH mục DOC). Giá trị mặc định là giả định kỹ thuật,
/// chỉnh trong cấu hình mục "Documents" khi chủ nghiệp vụ chốt.
/// </summary>
public sealed class DocumentOptions
{
    public const string SectionName = "Documents";

    public long MaxFileSizeBytes { get; set; } = 25L * 1024 * 1024;

    private static readonly string[] DefaultExtensions = [".pdf", ".docx", ".xlsx", ".png", ".jpg", ".jpeg"];

    /// <summary>
    /// Phần mở rộng được phép (trống = mặc định PDF, DOCX, XLSX, PNG, JPG). Loại nội dung lưu vào Mime_Type do hệ thống xác định
    /// từ chữ ký tệp, không lấy từ client. Không gán sẵn giá trị vì binder cấu hình nối thêm vào danh sách có sẵn thay vì thay thế.
    /// </summary>
    public List<string> AllowedExtensions { get; set; } = [];

    public IReadOnlyCollection<string> EffectiveExtensions => AllowedExtensions.Count > 0 ? AllowedExtensions : DefaultExtensions;
}
