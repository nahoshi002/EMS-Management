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
    DbSet<DocumentType> DocumentTypes { get; }
    DbSet<DocumentDetail> DocumentDetails { get; }
    DbSet<DocumentAssignment> DocumentAssignments { get; }
    DbSet<DocumentReadRequirement> DocumentReadRequirements { get; }
    DbSet<DocumentAttachmentProfile> DocumentAttachmentProfiles { get; }
}

/// <summary>
/// Mã quyền DOC. Ma trận sổ 06: Văn thư "Xem tạo sửa trình", APP "Xem phục vụ duyệt", AUD "Chỉ xem", EMP "Xem".
/// Trình, ký, phát hành tách mã riêng (BR-WF-02); duyệt thuộc SYS Workflow (NV-02).
/// </summary>
public static class DocumentPermissions
{
    [PermissionInfo("Xem văn bản", "Xem danh sách, chi tiết, phiên bản hiện hành, liên kết văn bản và xác nhận đã đọc.")]
    public const string Read = "DOC.Document.Read";
    [PermissionInfo("Tạo văn bản", "Tạo văn bản nháp.")]
    public const string Create = "DOC.Document.Create";

    /// <summary>Sửa siêu dữ liệu, tải lên phiên bản tệp, thêm liên kết – chỉ khi còn nháp.</summary>
    [PermissionInfo("Soạn văn bản", "Sửa văn bản, tải lên phiên bản mới, liên kết văn bản.")]
    public const string Update = "DOC.Document.Update";

    /// <summary>API-DOC-05 – Văn thư "Xem tạo sửa trình". Duyệt do người được giao trong SYS Workflow quyết (SYS.WorkflowTask.Decide).</summary>
    [PermissionInfo("Trình duyệt văn bản", "Trình văn bản vào quy trình duyệt.")]
    public const string Submit = "DOC.Document.Submit";

    [PermissionInfo("Ký văn bản", "Ký văn bản đã duyệt.")]
    public const string Sign = "DOC.Document.Sign";
    [PermissionInfo("Phát hành văn bản", "Phát hành văn bản tới phạm vi nhận.")]
    public const string Publish = "DOC.Document.Publish";

    /// <summary>Thay thế hoặc lưu trữ (AC08).</summary>
    [PermissionInfo("Thay thế / lưu trữ văn bản", "Đánh dấu văn bản bị thay thế hoặc lưu trữ.")]
    public const string Archive = "DOC.Document.Archive";

    /// <summary>FR-DOC-006: tải tệp – cần thêm quyền ở hồ sơ nguồn liên kết.</summary>
    [PermissionInfo("Tải tệp văn bản", "Tải tệp gốc của phiên bản văn bản.")]
    public const string Download = "DOC.Document.Download";

    /// <summary>FR-DOC-008: theo dõi ai đã xác nhận đọc phiên bản nào.</summary>
    [PermissionInfo("Theo dõi người đã đọc", "Xem ai đã đọc/xác nhận văn bản.")]
    public const string TrackRead = "DOC.DocumentRead.Read";

    /// <summary>Hoàn thiện DOC (chốt 2026-11-14).</summary>
    [PermissionInfo("Quản lý loại văn bản", "Thêm, sửa, ngừng loại văn bản trong danh mục (ký hiệu, thời hạn lưu mặc định).")]
    public const string TypeManage = "DOC.DocumentType.Manage";

    [PermissionInfo("Giao xử lý văn bản", "Giao văn bản cho nhân viên hoặc đơn vị xử lý kèm hạn, hủy việc đã giao.")]
    public const string AssignmentManage = "DOC.DocumentAssignment.Manage";

    [PermissionInfo("Yêu cầu xác nhận đã đọc", "Yêu cầu nhân viên hoặc đơn vị xác nhận đã đọc văn bản đã phát hành, theo dõi tiến độ.")]
    public const string ReadRequirementManage = "DOC.ReadRequirement.Manage";

    /// <summary>API-DOC-06.</summary>
    [PermissionInfo("Xem báo cáo văn bản", "Báo cáo văn bản theo kỳ: theo đơn vị, loại, hướng, trạng thái; tiến độ giao xử lý, xác nhận đã đọc, hạn lưu.")]
    public const string ReportRead = "DOC.Report.Read";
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
        PermissionDefinition.FromCode(DocumentPermissions.TypeManage),
        PermissionDefinition.FromCode(DocumentPermissions.AssignmentManage),
        PermissionDefinition.FromCode(DocumentPermissions.ReadRequirementManage),
        PermissionDefinition.FromCode(DocumentPermissions.ReportRead),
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
