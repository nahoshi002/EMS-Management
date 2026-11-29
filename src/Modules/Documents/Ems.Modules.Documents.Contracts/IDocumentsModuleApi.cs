using Ems.SharedKernel.Results;

namespace Ems.Modules.Documents.Contracts;

/// <summary>
/// Cổng công khai của DOC cho phân hệ khác (HR Employee_Contract.Document_ID, EQC Equipment_Certificate_Document.Document_Version_ID,
/// PUR, CER… – docs/modules/DOC.md "Phân hệ khác tham chiếu vào").
/// </summary>
public interface IDocumentsModuleApi
{
    /// <summary>Văn bản tồn tại trong công ty của phiên (kiểm tra tham chiếu, không theo phạm vi quyền).</summary>
    Task<bool> DocumentExistsAsync(Guid documentId, CancellationToken cancellationToken = default);

    Task<bool> DocumentVersionExistsAsync(Guid documentVersionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Người gọi hiện tại có được tải phiên bản này không (cùng điều kiện API-DOC-07: DOC.Document.Download, phạm vi văn bản,
    /// quyền xem hồ sơ nguồn liên kết – FR-DOC-006). EML dùng để chặn đính kèm tệp ngoài quyền (FR-EML-005).
    /// </summary>
    Task<bool> CanDownloadVersionAsync(Guid documentVersionId, CancellationToken cancellationToken = default);

    /// <summary>Tên tệp, loại, checksum của các phiên bản (ảnh chụp tệp đính kèm – BR-EML-01). Phiên bản không có bị bỏ qua.</summary>
    Task<IReadOnlyDictionary<Guid, DocumentVersionInfo>> GetVersionsAsync(IReadOnlyCollection<Guid> documentVersionIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Đọc nội dung tệp cho tác vụ hệ thống đã được duyệt (vd Worker gửi thư theo đợt đã duyệt). Kiểm tra checksum và ghi Audit_Log
    /// lượt đọc với <paramref name="purpose"/>; null nếu không có hoặc tệp hỏng. KHÔNG kiểm tra quyền người dùng – người gọi chịu trách nhiệm.
    /// </summary>
    Task<DocumentFileContent?> ReadVersionForSystemAsync(Guid documentVersionId, string purpose, CancellationToken cancellationToken = default);

    /// <summary>
    /// Văn bản liên kết với hồ sơ nguồn (Document_Link) mà người gọi được xem theo quyền DOC, kèm phiên bản hiện hành tại ngày <paramref name="on"/>
    /// (bản số lớn nhất có [From, To) chứa ngày) và hiệu lực xa nhất – vd hợp đồng khách hàng và gia hạn (FR-CRM-005).
    /// </summary>
    Task<IReadOnlyList<LinkedDocumentInfo>> GetLinkedDocumentsAsync(string sourceType, Guid sourceId, DateOnly on,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tạo văn bản chứng từ nội bộ thay người dùng (FR-HR-008 – chốt 2026-11-13: nhân viên tải chứng từ ngay trong đề nghị, không cần quyền DOC):
    /// kiểm tra loại/dung lượng tệp như API-DOC tải lên, tạo văn bản nháp loại <c>Chung_Tu</c> (mật độ Noi_Bo), phiên bản 1 và liên kết <c>Theo_Nguon</c>
    /// với hồ sơ nguồn. KHÔNG kiểm tra quyền người dùng – phân hệ gọi chịu trách nhiệm.
    /// </summary>
    Task<Result<DocumentVersionInfo>> CreateSystemEvidenceAsync(string name, string fileName, Stream content, string sourceType, Guid sourceId,
        CancellationToken cancellationToken = default);
}

/// <summary><paramref name="LatestEffectiveTo"/>: ngày hết hiệu lực của phiên bản có hiệu lực muộn nhất (null = không thời hạn hoặc chưa có).</summary>
public sealed record LinkedDocumentInfo(Guid DocumentId, string Code, string Name, string Type, string Status, int? CurrentVersionNumber,
    DateOnly? CurrentEffectiveFrom, DateOnly? CurrentEffectiveTo, DateOnly? LatestEffectiveTo);

public sealed record DocumentVersionInfo(Guid Id, Guid DocumentId, int VersionNumber, string FileName, string MimeType, long SizeBytes, string Checksum);

public sealed record DocumentFileContent(string FileName, string MimeType, byte[] Content, string Checksum);

// Thân yêu cầu HTTP.

/// <summary>FR-DOC-001 theo sổ 06: mã, tên, loại, mức phân loại. Số/quyển/kỳ đánh số, đơn vị, độ khẩn chưa có trong sổ 06.</summary>
public sealed record SaveDocumentRequest(string Code, string Name, string Type, string Classification);

public sealed record CreateDocumentLinkRequest(string SourceType, Guid SourceId, string AccessPolicy);
