using Ems.SharedKernel.Domain;

namespace Ems.Modules.Documents.Domain;

/// <summary>
/// Hành vi của Document (FR-DOC-001, 002, CL09 <c>Document_Publish()</c>). Thuộc tính sinh trong Generated/Document.g.cs.
/// Vòng đời (tài liệu 04 mục 2, AC08, BR-WF-02 – duyệt, ký, phát hành là các trạng thái riêng):
/// <code>
/// Draft ─Review→ Reviewed ─Sign→ Signed ─Publish→ Published ─Supersede→ Superseded ─Archive→ Archived
///                    └──────────Publish (không cần ký)──┘          └──────────Archive──────────────┘
/// </code>
/// Chỉ bản nháp được sửa siêu dữ liệu, thêm phiên bản tệp, thêm liên kết: phiên bản đã dùng để duyệt giữ nguyên
/// nội dung, checksum và liên kết (BR-DOC-01, FR-DOC-002).
/// </summary>
public sealed partial class Document
{
    private static readonly StateMachine<DocumentStatus> Transitions = new StateMachine<DocumentStatus>("DOC_DOCUMENT")
        .Allow(DocumentStatus.Draft, DocumentStatus.Reviewed)
        .Allow(DocumentStatus.Reviewed, DocumentStatus.Signed, DocumentStatus.Published)
        .Allow(DocumentStatus.Signed, DocumentStatus.Published)
        .Allow(DocumentStatus.Published, DocumentStatus.Superseded, DocumentStatus.Archived)
        .Allow(DocumentStatus.Superseded, DocumentStatus.Archived);

    public static Document Create(Guid companyId, string code, string name, string type, string classification)
    {
        var document = new Document { CompanyId = Guard.Required(companyId, "companyId"), Status = DocumentStatus.Draft };
        document.SetMetadata(code, name, type, classification);
        return document;
    }

    public bool IsDraft => Status == DocumentStatus.Draft;

    /// <summary>Đã phát hành hoặc từng phát hành (bản cũ vẫn truy xuất được – AC08).</summary>
    public bool IsReleased => Status is DocumentStatus.Published or DocumentStatus.Superseded or DocumentStatus.Archived;

    public void UpdateMetadata(string code, string name, string type, string classification)
    {
        EnsureDraft();
        SetMetadata(code, name, type, classification);
    }

    /// <summary>Phiên bản tệp và liên kết chỉ thêm khi còn nháp (BR-DOC-01).</summary>
    public void EnsureDraft() => Guard.Against(!IsDraft, DocumentErrors.NotEditable);

    /// <summary>AC08 "Kiểm tra và trình duyệt" → "Được duyệt": phải có nội dung (ít nhất một phiên bản tệp).</summary>
    public void Review(bool hasVersion)
    {
        Guard.Against(!hasVersion, DocumentErrors.NoVersion);
        Status = Transitions.Move(Status, DocumentStatus.Reviewed);
    }

    /// <summary>
    /// Ký số VNPT SmartCA (2026-11-28, chủ dự án): ký văn bản đã duyệt KHÔNG đổi trạng thái quy trình; bản đã ký lưu thành phiên bản mới, bản gốc giữ nguyên
    /// (AC08 "Ký và lưu kết quả với bản gốc"). Chỉ khi Đã duyệt hoặc Đã ký (ghi nhận tay), chưa phát hành.
    /// </summary>
    public void EnsureCanDigitallySign() =>
        Guard.Against(Status is not (DocumentStatus.Reviewed or DocumentStatus.Signed), DocumentErrors.DigitalSignNotAllowed);

    /// <summary>AC08 "Cần chữ ký theo quy trình" → "Ký và lưu kết quả với bản gốc".</summary>
    public void Sign() => Status = Transitions.Move(Status, DocumentStatus.Signed);

    /// <summary>CL09 Document_Publish(): phát hành bản bất biến có hiệu lực (AC08, SQ11).</summary>
    public void Publish()
    {
        Status = Transitions.Move(Status, DocumentStatus.Published);
        Raise(new DocumentPublished(Id, Code));
    }

    /// <summary>AC08 "Thay thế hoặc lưu trữ theo chính sách".</summary>
    public void Supersede() => Status = Transitions.Move(Status, DocumentStatus.Superseded);

    public void Archive() => Status = Transitions.Move(Status, DocumentStatus.Archived);

    /// <summary>
    /// Hết hạn lưu (FR-DOC-007, chốt 2026-11-14): Worker chuyển Lưu trữ từ mọi trạng thái chưa lưu trữ – kể cả văn bản đến chỉ được ghi nhận, chưa từng phát hành.
    /// Trả false nếu đã lưu trữ.
    /// </summary>
    public bool ArchiveForRetention()
    {
        if (Status == DocumentStatus.Archived) return false;
        Status = DocumentStatus.Archived;
        return true;
    }

    private void SetMetadata(string code, string name, string type, string classification)
    {
        Code = Guard.Required(code, "code", 80);
        Name = Guard.Required(name, "name", 300);
        Type = Guard.Required(type, "type", 50);
        Classification = Guard.Required(classification, "classification", 30);
    }
}

/// <summary>Văn bản đã phát hành – Worker dùng để giao xử lý/nhắc xác nhận đã đọc (AC08 "Giao xử lý hoặc xác nhận đã đọc").</summary>
public sealed record DocumentPublished(Guid DocumentId, string DocumentCode) : DomainEvent;
