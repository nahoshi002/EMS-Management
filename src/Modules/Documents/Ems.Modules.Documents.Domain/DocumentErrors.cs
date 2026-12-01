using Ems.SharedKernel.Results;

namespace Ems.Modules.Documents.Domain;

public static class DocumentErrors
{
    /// <summary>FR-DOC-002, BR-DOC-01, SQ11: bản đã trình duyệt/phát hành giữ nguyên nội dung.</summary>
    public static readonly Error NotEditable = Error.Conflict(
        "DOC_DOCUMENT_NOT_EDITABLE",
        "Văn bản không còn ở trạng thái nháp: nội dung, tệp và liên kết đã dùng để duyệt được giữ nguyên; thay đổi bằng văn bản thay thế (FR-DOC-002, BR-DOC-01).");

    public static readonly Error NoVersion = Error.BusinessRule(
        "DOC_DOCUMENT_HAS_NO_VERSION", "Văn bản chưa có phiên bản tệp nào để trình duyệt (AC08).");

    public static readonly Error InvalidVersionNumber = Error.Validation("versionNumber", "Số phiên bản phải từ 1.");

    public static readonly Error EmptyFile = Error.Validation("DOC_FILE_EMPTY", "Tệp rỗng.",
        new Dictionary<string, string[]> { ["file"] = ["Tệp rỗng."] });

    public static readonly Error InvalidChecksum = Error.Validation("checksum", "Checksum SHA-256 phải có 64 ký tự.");

    public static readonly Error EffectiveRangeInvalid = Error.Validation("DOC_VERSION_EFFECTIVE_RANGE_INVALID",
        "Ngày hết hiệu lực phải sau ngày bắt đầu hiệu lực.",
        new Dictionary<string, string[]> { ["effectiveTo"] = ["Ngày hết hiệu lực phải sau ngày bắt đầu hiệu lực."] });

    /// <summary>NAH thiết kế mục DOC: kiểm soát loại tệp và dung lượng khi tiếp nhận.</summary>
    public static Error FileTypeNotAllowed(string mimeType) => Error.Validation("DOC_FILE_TYPE_NOT_ALLOWED",
        Texts.F("Loại tệp '{0}' không được phép hoặc nội dung tệp không khớp loại đã khai báo.", mimeType),
        new Dictionary<string, string[]> { ["file"] = ["Loại tệp không được phép."] });

    public static Error FileTooLarge(long maxBytes) => Error.Validation("DOC_FILE_TOO_LARGE",
        Texts.F("Tệp vượt dung lượng cho phép ({0} MB).", maxBytes / (1024 * 1024)),
        new Dictionary<string, string[]> { ["file"] = ["Tệp vượt dung lượng cho phép."] });

    /// <summary>BR-DOC-01: checksum lưu cùng phiên bản không khớp nội dung đọc từ kho tệp.</summary>
    public static readonly Error FileIntegrityFailed = Error.Failure(
        "DOC_FILE_INTEGRITY_FAILED", "Tệp trong kho không khớp checksum đã lưu; đã chặn tải và cần kiểm tra kho tệp.");

    /// <summary>Cấu hình "Trình ký văn bản" = Off (chốt 2026-11-28, ADR-0010).</summary>
    public static readonly Error SigningDisabled = Error.Conflict("DOC_SIGNING_DISABLED",
        "Bước ký văn bản đang tắt trong Cấu hình hệ thống (Trình duyệt & trình ký).");

    /// <summary>Cấu hình "Trình ký văn bản" = Required: phải Đã ký mới phát hành.</summary>
    public static readonly Error SignatureRequired = Error.Conflict("DOC_SIGNATURE_REQUIRED",
        "Văn bản phải được ký (ghi nhận đã ký hoặc ký số) trước khi phát hành.");

    /// <summary>Phát hành một bước chỉ dùng được khi trình duyệt văn bản đang tắt.</summary>
    public static readonly Error ApprovalRequired = Error.Conflict("DOC_APPROVAL_REQUIRED",
        "Văn bản đang phải trình duyệt – trình duyệt trước rồi mới phát hành.");

    public static readonly Error DigitalSignNotAllowed = Error.Conflict("DOC_DIGITAL_SIGN_NOT_ALLOWED",
        "Chỉ ký số văn bản đã duyệt và chưa phát hành.");

    public static readonly Error DigitalSignNeedsPdf = Error.Validation("DOC_DIGITAL_SIGN_NEEDS_PDF",
        "Phiên bản mới nhất không phải PDF – chuyển tệp sang PDF trước khi ký số (tải PDF lên khi văn bản còn nháp).", null);

    public static readonly Error FileMissing = Error.Failure("DOC_FILE_MISSING", "Không tìm thấy tệp trong kho tệp.");

    /// <summary>Quy tắc 11: loại nguồn phải nằm trong danh mục cho phép (có bộ kiểm tra của phân hệ sở hữu).</summary>
    public static Error SourceTypeNotSupported(string sourceType) => new("DOC_SOURCE_TYPE_NOT_SUPPORTED",
        Texts.F("Loại hồ sơ nguồn '{0}' chưa được hỗ trợ liên kết.", sourceType), ErrorType.BusinessRule)
    {
        FieldErrors = new Dictionary<string, string[]> { ["sourceType"] = ["Loại hồ sơ nguồn không hợp lệ."] },
    };

    /// <summary>FR-DOC-006, BR-DOC-01: tải tệp cần quyền ở hồ sơ nguồn và ở kho tài liệu.</summary>
    public static readonly Error SourceAccessDenied = Error.Forbidden(
        "DOC_SOURCE_ACCESS_DENIED", "Bạn không có quyền ở hồ sơ nghiệp vụ liên kết với văn bản này (FR-DOC-006).");

    /// <summary>AC08: giao xử lý/xác nhận đã đọc sau khi phát hành.</summary>
    public static readonly Error ReadRequiresPublished = Error.Conflict(
        "DOC_READ_REQUIRES_PUBLISHED", "Chỉ xác nhận đã đọc văn bản đang phát hành (AC08).");
}
