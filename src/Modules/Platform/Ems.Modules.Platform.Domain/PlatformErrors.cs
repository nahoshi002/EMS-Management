using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Domain;

public static class PlatformErrors
{
    public static readonly Error VersionNotEditable = Error.Conflict(
        "WORKFLOW_VERSION_NOT_EDITABLE", "Phiên bản quy trình đã kích hoạt là bất biến; tạo phiên bản mới (FR-SYS-002).");

    public static readonly Error InstanceNotSubmitted = Error.Conflict(
        "WORKFLOW_INSTANCE_NOT_SUBMITTED", "Quy trình không ở trạng thái chờ xác định người duyệt.");

    public static readonly Error InvalidOutcome = Error.Failure("WORKFLOW_INVALID_OUTCOME", "Kết quả quy trình không hợp lệ.");

    /// <summary>FR-SYS-003: không duyệt lặp hai lần cùng bước.</summary>
    public static readonly Error TaskNotPending = Error.Conflict(
        "WORKFLOW_TASK_NOT_PENDING", "Bước này không còn chờ quyết định (đã quyết, chưa tới lượt hoặc quy trình đã kết thúc).");

    public static readonly Error ReasonRequired = Error.Validation(
        "reason", "Từ chối hoặc trả bổ sung phải có lý do (FR-SYS-003).");

    public static readonly Error TaskNotAssigned = Error.Forbidden(
        "WORKFLOW_TASK_NOT_ASSIGNED", "Bạn không được giao bước này và không có ủy quyền còn hiệu lực từ người được giao (FR-IAM-006).");

    /// <summary>FR-SYS-004, BR-WF-01.</summary>
    public static readonly Error SelfApprovalForbidden = Error.BusinessRule(
        "WORKFLOW_SELF_APPROVAL_FORBIDDEN", "Người lập hoặc người trình không được tự duyệt bước cuối (FR-SYS-004).");

    /// <summary>BR-WF-01: đổi nội dung trọng yếu cần trình lại.</summary>
    public static readonly Error ResourceChanged = Error.Conflict(
        "WORKFLOW_RESOURCE_CHANGED", "Hồ sơ đã thay đổi sau khi trình; không thể duyệt phiên bản cũ – trả bổ sung để trình lại (BR-WF-01).");

    public static readonly Error AlreadyRunning = Error.Conflict(
        "WORKFLOW_ALREADY_RUNNING", "Hồ sơ đang có quy trình duyệt chưa kết thúc.");

    public static readonly Error NoActiveVersion = Error.BusinessRule(
        "WORKFLOW_NO_ACTIVE_VERSION", "Chưa có quy trình đang hiệu lực cho loại hồ sơ này.");

    public static readonly Error NoApplicableStep = Error.BusinessRule(
        "WORKFLOW_NO_APPLICABLE_STEP", "Không có bước duyệt nào áp dụng cho hồ sơ này theo phiên bản quy trình hiện hành.");

    public static Error ResourceTypeNotSupported(string resourceType) => new("WORKFLOW_RESOURCE_TYPE_NOT_SUPPORTED",
        Texts.F("Loại hồ sơ '{0}' chưa hỗ trợ quy trình duyệt.", resourceType), ErrorType.BusinessRule)
    {
        FieldErrors = new Dictionary<string, string[]> { ["resourceType"] = ["Loại hồ sơ không hợp lệ."] },
    };

    public static readonly Error DefinitionConflict = Error.Conflict(
        "WORKFLOW_DEFINITION_RESOURCE_CONFLICT", "Loại hồ sơ này đã có một quy trình đang dùng.");

    public static Error ApproverReferenceInvalid(string message) => Error.Validation("WORKFLOW_DEFINITION_INVALID", message,
        new Dictionary<string, string[]> { ["definition"] = [message] });

    // ---- Import_Batch (FR-SYS-006) ----

    public static Error ImportTypeNotSupported(string type) => new("IMPORT_TYPE_NOT_SUPPORTED",
        Texts.F("Loại nhập '{0}' chưa được hỗ trợ.", type), ErrorType.BusinessRule)
    {
        FieldErrors = new Dictionary<string, string[]> { ["type"] = ["Loại nhập không hợp lệ."] },
    };

    public static Error ImportFileInvalid(string message) => Error.Validation("IMPORT_FILE_INVALID", message,
        new Dictionary<string, string[]> { ["file"] = [message] });

    /// <summary>FR-SYS-006: nạp lại lô đã có (cùng loại, cùng nội dung tệp) không sinh bản ghi trùng.</summary>
    public static Error ImportBatchDuplicate(Guid existingId) => Error.Conflict(
        "IMPORT_BATCH_DUPLICATE", Texts.F("Tệp này đã được nạp trong lô {0}; không nạp lại.", existingId));

    public static readonly Error ImportFileMismatch = Error.BusinessRule(
        "IMPORT_FILE_MISMATCH", "Tệp gửi khi xác nhận khác tệp đã kiểm tra (mã băm không khớp); tải lên và kiểm tra lại.");

    public static readonly Error ImportErrorFileMissing = Error.NotFound("IMPORT_ERROR_FILE_NOT_FOUND", "Lô không có tệp lỗi.");

    // ---- Integration_Message (BR-INT-01, NFR-INT-001) ----

    public static Error IntegrationSystemNotSupported(string system) => new("INTEGRATION_SYSTEM_NOT_SUPPORTED",
        Texts.F("Hệ thống '{0}' chưa được cấu hình tích hợp (NV-05).", system), ErrorType.BusinessRule)
    {
        FieldErrors = new Dictionary<string, string[]> { ["systemCode"] = ["Hệ thống không hợp lệ."] },
    };

    public static readonly Error IntegrationPayloadConflict = Error.Conflict(
        "INTEGRATION_EVENT_CONFLICT", "Mã sự kiện đã nhận với nội dung khác; đã đưa vào đối soát (BR-INT-01).");

    public static readonly Error IntegrationInProgress = Error.Conflict(
        "INTEGRATION_EVENT_IN_PROGRESS", "Sự kiện đang được xử lý.");

    public static readonly Error IntegrationNeedsReconciliation = Error.Conflict(
        "INTEGRATION_EVENT_NEEDS_RECONCILIATION", "Sự kiện đang chờ đối soát; chỉ nạp lại sau khi được cho phép (BR-INT-01).");

    public static readonly Error IntegrationClosed = Error.Conflict(
        "INTEGRATION_EVENT_CLOSED", "Sự kiện đã được đối soát và đóng; không xử lý lại.");

    public static readonly Error OnlyCreatorCanSubmit = Error.Forbidden(
        "WORKFLOW_SUBMIT_NOT_CREATOR", "Chỉ người tạo quy trình được trình.");

    public static readonly Error OnlySubmitterCanWithdraw = Error.Forbidden(
        "WORKFLOW_WITHDRAW_NOT_SUBMITTER", "Chỉ người trình được rút hồ sơ.");
}
