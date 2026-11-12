using Ems.SharedKernel.Domain;

namespace Ems.Modules.Documents.Domain;

/// <summary>Liên kết văn bản với hồ sơ nghiệp vụ nguồn (FR-DOC-005, CL09 L01). Liên kết đa loại: không FK (quy tắc 11).</summary>
public sealed partial class DocumentLink
{
    public static DocumentLink Create(Guid companyId, Guid documentId, string sourceType, Guid sourceId, string accessPolicy) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        DocumentId = Guard.Required(documentId, "documentId"),
        SourceType = Guard.Required(sourceType, "sourceType", 100),
        SourceId = Guard.Required(sourceId, "sourceId"),
        AccessPolicy = Guard.Required(accessPolicy, "accessPolicy", 100),
    };
}

/// <summary>Xác nhận đã đọc đúng phiên bản (FR-DOC-008, bảng chỉ thêm). Đọc bản cũ không tính là đã đọc bản mới.</summary>
public sealed partial class DocumentRead
{
    public static DocumentRead Create(Guid companyId, Guid documentVersionId, Guid userId, DateTimeOffset readAt) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        DocumentVersionId = Guard.Required(documentVersionId, "documentVersionId"),
        UserId = Guard.Required(userId, "userId"),
        ReadAt = readAt,
    };
}
