using Ems.SharedKernel.Results;

namespace Ems.Modules.Asset.Domain;

/// <summary>Lỗi nghiệp vụ AST/EQC (mã ổn định, dẫn FR/BR).</summary>
public static class AssetErrors
{
    private static Dictionary<string, string[]> Field(string field, string message) => new() { [field] = [message] };

    // ---- AST ----

    public static readonly Error EquipmentTypeInactive = Error.BusinessRule("AST_EQUIPMENT_TYPE_INACTIVE",
        "Nhóm thiết bị đã ngừng dùng, không gán cho thiết bị mới.");

    /// <summary>FR-AST-001: mã định danh (mã, nhóm) chỉ đổi khi hồ sơ còn nháp.</summary>
    public static readonly Error EquipmentIdentityLocked = Error.Conflict("AST_EQUIPMENT_IDENTITY_LOCKED",
        "Thiết bị đã phát hành: không đổi mã hoặc nhóm thiết bị (FR-AST-001).");

    /// <summary>FR-AST-006: thiết bị thanh lý chỉ còn tra cứu.</summary>
    public static readonly Error EquipmentDisposed = Error.Conflict("AST_EQUIPMENT_DISPOSED",
        "Thiết bị đã thanh lý: chỉ tra cứu hồ sơ cũ, không nhận giao dịch mới (FR-AST-006).");

    public static readonly Error EquipmentNotDraft = Error.Conflict("AST_EQUIPMENT_NOT_DRAFT",
        "Chỉ trình duyệt được hồ sơ thiết bị còn nháp.");

    public static readonly Error EquipmentNotActive = Error.Conflict("AST_EQUIPMENT_NOT_ACTIVE",
        "Thiết bị chưa phát hành (đang nháp) hoặc đã thanh lý.");

    /// <summary>FR-AST-001: sê-ri trùng phải được kiểm tra trước khi ghi nhận mới (cùng model).</summary>
    public static readonly Error SerialDuplicate = Error.Conflict("AST_EQUIPMENT_SERIAL_DUPLICATE",
        "Đã có thiết bị cùng model và số sê-ri (FR-AST-001).");

    /// <summary>Thiết kế NAH M05: thiết bị đang sửa chữa hoặc bị dừng sử dụng không được cấp phát.</summary>
    public static readonly Error EquipmentNotOperational = Error.Conflict("AST_EQUIPMENT_NOT_OPERATIONAL",
        "Thiết bị đang hỏng hoặc đang bảo trì: không được cấp phát (thiết kế NAH M05).");

    /// <summary>FR-AST-005: thiết bị hỏng giữ trạng thái dừng đến khi có xác nhận khôi phục.</summary>
    public static readonly Error EquipmentHasOpenMaintenance = Error.Conflict("AST_EQUIPMENT_HAS_OPEN_MAINTENANCE",
        "Thiết bị còn yêu cầu báo hỏng hoặc bảo trì chưa hoàn thành: khôi phục bằng cách hoàn thành yêu cầu đó (FR-AST-005).");

    public static readonly Error DisposalBlockedByAssignment = Error.Conflict("AST_EQUIPMENT_DISPOSAL_ASSIGNED",
        "Thiết bị đang được bàn giao hoặc có lịch sử dụng chưa kết thúc: thu hồi, hủy lịch trước khi thanh lý (FR-AST-006).");

    /// <summary>FR-AST-003: không có hai bàn giao sử dụng độc quyền cùng hiệu lực.</summary>
    public static readonly Error AssignmentOverlap = Error.Conflict("AST_ASSIGNMENT_OVERLAP",
        "Thiết bị đã có bàn giao khác trong khoảng thời gian này (FR-AST-003).");

    /// <summary>FR-AST-002: người nhận xác nhận bàn giao.</summary>
    public static readonly Error AssignmentNotReceiver = Error.Forbidden("AST_ASSIGNMENT_NOT_RECEIVER",
        "Chỉ người nhận (nhân viên được giao, hoặc người phụ trách đơn vị khi giao cho đơn vị) mới xác nhận bàn giao (FR-AST-002).");

    public static readonly Error AssignmentReturnInvalid = Error.Validation("AST_ASSIGNMENT_RETURN_INVALID",
        "Thời điểm thu hồi phải sau thời điểm bắt đầu và không ở tương lai.", Field("endAt", "Thời điểm thu hồi không hợp lệ."));

    public static readonly Error MaintenanceDueDateRequired = Error.Validation("AST_MAINTENANCE_DUE_DATE_REQUIRED",
        "Bảo trì phòng ngừa cần ngày đến hạn (FR-AST-004).", Field("dueDate", "Bắt buộc với bảo trì phòng ngừa."));

    /// <summary>FR-AST-004: hoàn thành cần kết quả và người xác nhận.</summary>
    public static readonly Error MaintenanceResultRequired = Error.Validation("AST_MAINTENANCE_RESULT_REQUIRED",
        "Hoàn thành bảo trì/sửa chữa cần ghi kết quả (FR-AST-004).", Field("result", "Bắt buộc khi hoàn thành."));

    public static readonly Error CostNegative = Error.Validation("cost", "Chi phí không được âm.");

    public static readonly Error BookingOverlap = Error.Conflict("AST_BOOKING_OVERLAP",
        "Thiết bị đã có lịch sử dụng khác trùng khoảng thời gian.");

    public static readonly Error BookingInPast = Error.Validation("AST_BOOKING_IN_PAST",
        "Khoảng sử dụng đã kết thúc.", Field("endAt", "Thời điểm kết thúc phải sau hiện tại."));

    public static readonly Error BookingWindowOver = Error.Conflict("AST_BOOKING_WINDOW_OVER",
        "Lịch sử dụng đã hết khoảng thời gian đặt; hãy đặt lịch mới.");

    public static readonly Error BookingNotOwner = Error.Forbidden("AST_BOOKING_NOT_OWNER",
        "Chỉ người đặt lịch hoặc người có quyền quản lý lịch mới thao tác được.");

    /// <summary>FR-EQC-010, BR-EQC-06: chỉ Eligible mới được đặt lịch/bắt đầu.</summary>
    public static readonly Error NotEligible = Error.Conflict("EQC_EQUIPMENT_NOT_ELIGIBLE",
        "Thiết bị chưa đủ điều kiện sử dụng trong khoảng thời gian đề nghị (FR-EQC-010).");

    public static readonly Error IntervalInvalid = Error.Validation("EQC_USE_INTERVAL_INVALID",
        "Thời điểm kết thúc phải sau thời điểm bắt đầu (khoảng [đầu, cuối)).", Field("useTo", "Phải sau useFrom."));

    // ---- EQC ----

    /// <summary>ERD18: yêu cầu áp cho đúng một nhóm thiết bị hoặc một thiết bị cá thể.</summary>
    public static readonly Error RequirementTargetInvalid = Error.Validation("EQC_REQUIREMENT_TARGET_INVALID",
        "Yêu cầu giấy phải áp cho đúng một nhóm thiết bị (Equipment_Type_ID) hoặc một thiết bị (Equipment_ID).",
        Field("equipmentTypeId", "Chọn nhóm hoặc thiết bị, không cả hai."));

    /// <summary>BR-EQC-01: phiên bản hiệu lực mới bắt đầu sau phiên bản hiện có.</summary>
    public static readonly Error RequirementVersionOrder = Error.Conflict("EQC_REQUIREMENT_VERSION_ORDER",
        "Phiên bản yêu cầu mới phải bắt đầu sau ngày bắt đầu của phiên bản mới nhất cùng loại (BR-EQC-01).");

    public static readonly Error RequirementEndInvalid = Error.Validation("EQC_REQUIREMENT_END_INVALID",
        "Ngày kết thúc áp dụng phải sau ngày bắt đầu và chỉ được rút ngắn.", Field("effectiveTo", "Không hợp lệ."));

    /// <summary>FR-EQC-004: ngày hết hiệu lực không trước ngày bắt đầu.</summary>
    public static readonly Error CertificateValidityInvalid = Error.Validation("EQC_CERTIFICATE_VALIDITY_INVALID",
        "Ngày hết hiệu lực không được trước ngày bắt đầu hiệu lực (FR-EQC-004).", Field("validTo", "Trước ngày bắt đầu."));

    public static readonly Error CertificateValidFromRequired = Error.Validation("EQC_CERTIFICATE_VALID_FROM_REQUIRED",
        "Thiếu ngày/thời điểm bắt đầu hiệu lực theo cách chuẩn hóa đã chọn (D16).", Field("validFrom", "Bắt buộc."));

    /// <summary>BR-EQC-04: No_Expiry không đi cùng ngày hết hạn.</summary>
    public static readonly Error CertificateNoExpiryWithEnd = Error.Validation("EQC_CERTIFICATE_NO_EXPIRY_WITH_END",
        "Hồ sơ không thời hạn không ghi ngày hết hiệu lực (BR-EQC-04).", Field("noExpiry", "Bỏ ngày hết hạn hoặc bỏ No_Expiry."));

    /// <summary>FR-EQC-005, UAT-X-007: ngày trống không phải vô thời hạn.</summary>
    public static readonly Error CertificateMissingExpiry = Error.BusinessRule("EQC_CERTIFICATE_MISSING_EXPIRY",
        "Thiếu ngày hết hiệu lực: ngày trống không được coi là vô thời hạn (FR-EQC-005, BR-EQC-04).");

    public static readonly Error CertificateNotDraft = Error.Conflict("EQC_CERTIFICATE_NOT_DRAFT",
        "Giấy đã trình hoặc đã hiệu lực: nội dung dùng để phê duyệt được giữ nguyên (FR-EQC-007).");

    /// <summary>FR-EQC-003, FR-EQC-006, tài liệu 05 mục chuyển đổi dữ liệu: thiếu phạm vi hoặc tệp không được xác nhận.</summary>
    public static readonly Error CertificateIncompleteForVerify = Error.BusinessRule("EQC_CERTIFICATE_INCOMPLETE",
        "Giấy chưa có phạm vi thông số hoặc tệp bằng chứng: không xác minh đạt được (FR-EQC-003, FR-EQC-006).");

    public static readonly Error VerificationDecisionInvalid = Error.Validation("EQC_VERIFICATION_DECISION_INVALID",
        "Kết luận xác minh không hợp lệ: Verified phải kèm Accepted hoặc Not_Accepted; Needs_Info/Rejected không kèm Accepted.",
        Field("acceptanceResult", "Không hợp lệ."));

    /// <summary>FR-EQC-006: chỉ giấy đã xác minh và được chấp nhận mới trình phê duyệt nội bộ.</summary>
    public static readonly Error CertificateNotAccepted = Error.BusinessRule("EQC_CERTIFICATE_NOT_ACCEPTED",
        "Giấy chưa được xác minh đạt và chấp nhận kết quả (FR-EQC-006).");

    /// <summary>FR-EQC-007: kỳ trước phải cùng thiết bị và cùng loại.</summary>
    public static readonly Error PreviousCertificateMismatch = Error.BusinessRule("EQC_PREVIOUS_CERTIFICATE_MISMATCH",
        "Hồ sơ kỳ trước phải cùng thiết bị và cùng loại kiểm định/hiệu chuẩn (FR-EQC-007).");

    public static readonly Error CertificateDocumentDuplicate = Error.Conflict("EQC_CERTIFICATE_DOCUMENT_DUPLICATE",
        "Phiên bản tệp này đã gắn với giấy.");

    /// <summary>B8: chỉ hủy nháp đã bị từ chối hoặc không chấp nhận kết quả.</summary>
    public static readonly Error CertificateNotRejected = Error.Conflict("EQC_CERTIFICATE_NOT_REJECTED",
        "Chỉ hủy được giấy nháp đã bị từ chối hoặc không chấp nhận kết quả.");

    /// <summary>C10: bàn giao thiết bị thuộc diện kiểm định/hiệu chuẩn phải Eligible (docs/architecture/equipment-eligibility.md).</summary>
    public static readonly Error AssignmentNotEligible = Error.Conflict("EQC_ASSIGNMENT_NOT_ELIGIBLE",
        "Thiết bị phải kiểm định/hiệu chuẩn chưa đủ điều kiện sử dụng (Eligible) trong khoảng bàn giao.");
}
