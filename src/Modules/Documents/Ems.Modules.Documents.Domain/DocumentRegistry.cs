using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Documents.Domain;

// Hoàn thiện DOC (chốt 2026-11-14): danh mục loại, thông tin văn bản đến/đi theo đơn vị + loại (FR-DOC-001), hạn lưu (FR-DOC-007), giao xử lý (FR-DOC-003),
// yêu cầu xác nhận đã đọc theo phiên bản (FR-DOC-008).

public sealed partial class DocumentType
{
    public static DocumentType Create(Guid companyId, string code, string name, string symbol, int? retentionYears,
        DocumentTypeNumberMode numberMode = DocumentTypeNumberMode.Manual, string? numberPattern = null,
        DocumentTypeApprovalMode approvalMode = DocumentTypeApprovalMode.Inherit,
        DocumentTypeIssuerMode issuerMode = DocumentTypeIssuerMode.Company, Guid? issuerDepartmentId = null)
    {
        var type = new DocumentType { CompanyId = Guard.Required(companyId, "companyId"), Code = Guard.Required(code, "code", 30).Trim(), Status = DocumentTypeStatus.Active };
        type.Update(name, symbol, retentionYears, numberMode, numberPattern, approvalMode, issuerMode, issuerDepartmentId);
        return type;
    }

    /// <summary>
    /// TN-12 (chốt 2026-12-10): cách đánh số + mẫu số + chế độ duyệt của loại. Đổi mẫu không đánh lại số đã cấp (số lưu sẵn trong Document_Detail_Number).
    /// Đơn vị ban hành (sửa 2026-12-10): bệnh viện / một phòng-khoa cố định / đơn vị của văn bản – quyết định {co_quan} và sổ đánh số (đơn vị ban hành × năm).
    /// </summary>
    public void Update(string name, string symbol, int? retentionYears,
        DocumentTypeNumberMode numberMode = DocumentTypeNumberMode.Manual, string? numberPattern = null,
        DocumentTypeApprovalMode approvalMode = DocumentTypeApprovalMode.Inherit,
        DocumentTypeIssuerMode issuerMode = DocumentTypeIssuerMode.Company, Guid? issuerDepartmentId = null)
    {
        Guard.Against(issuerMode == DocumentTypeIssuerMode.Department && (issuerDepartmentId is null || issuerDepartmentId == Guid.Empty),
            RegistryErrors.IssuerDepartmentRequired);
        Guard.Against(retentionYears is < 1 or > 100, RegistryErrors.RetentionInvalid);
        var pattern = string.IsNullOrWhiteSpace(numberPattern) ? null : numberPattern.Trim();
        if (numberMode == DocumentTypeNumberMode.Auto)
        {
            Guard.Against(pattern is null, RegistryErrors.PatternRequired);
            Guard.Against(!DocumentNumberPattern.IsValid(pattern!), RegistryErrors.PatternInvalid);
        }
        Name = Guard.Required(name, "name", 200).Trim();
        Symbol = Guard.Required(symbol, "symbol", 20).Trim();
        RetentionYears = retentionYears;
        NumberMode = numberMode;
        NumberPattern = numberMode == DocumentTypeNumberMode.Auto ? Guard.Optional(pattern, "numberPattern", 100) : null;
        ApprovalMode = approvalMode;
        IssuerMode = issuerMode;
        IssuerDepartmentId = issuerMode == DocumentTypeIssuerMode.Department ? issuerDepartmentId : null;
    }

    /// <summary>Đơn vị ban hành của văn bản thuộc loại này: null = bệnh viện; phòng-khoa cố định; hoặc đơn vị quản lý của văn bản.</summary>
    public Guid? IssuerFor(Guid documentDepartmentId) => IssuerMode switch
    {
        DocumentTypeIssuerMode.Department => IssuerDepartmentId,
        DocumentTypeIssuerMode.Document => documentDepartmentId,
        _ => null,
    };

    /// <summary>Đánh số tự động chỉ cho văn bản đi/nội bộ; văn bản đến luôn ghi số gốc của nơi gửi (nhập tay).</summary>
    public bool AutoNumbers(DocumentDetailDirection direction) => NumberMode == DocumentTypeNumberMode.Auto && direction != DocumentDetailDirection.Incoming;

    /// <summary>Văn bản đi phải có số trước khi phát hành chỉ khi loại đánh số nhập tay.</summary>
    public bool NeedsManualNumber(DocumentDetailDirection direction) =>
        NumberMode == DocumentTypeNumberMode.Manual && direction == DocumentDetailDirection.Outgoing;

    /// <summary>Ghi đè chế độ duyệt chung: null = theo cấu hình chung, true = luôn duyệt, false = không duyệt.</summary>
    public bool? ApprovalOverride => ApprovalMode switch
    {
        DocumentTypeApprovalMode.Always => true,
        DocumentTypeApprovalMode.Never => false,
        _ => null,
    };

    public void SetActive(bool active) => Status = active ? DocumentTypeStatus.Active : DocumentTypeStatus.Inactive;

    public bool IsActive => Status == DocumentTypeStatus.Active;
}

public sealed partial class DocumentDetail
{
    public static DocumentDetail Create(Guid companyId, Guid documentId) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), DocumentId = Guard.Required(documentId, "documentId") };

    /// <summary>
    /// Số nhập tay (chốt 2026-11-14) – không trùng trong sổ (loại × hướng) và năm sổ = năm của ngày văn bản (chặn ở ứng dụng + chỉ mục duy nhất).
    /// Văn bản đến bắt buộc số, ngày văn bản và nơi gửi của văn bản gốc. Hạn lưu = ngày văn bản (hoặc hôm nay) + thời hạn của loại; loại không thời hạn → vĩnh viễn.
    /// </summary>
    public void Set(DocumentType type, Guid departmentId, DocumentDetailDirection direction, string? number, DateOnly? documentDate, DateOnly? receivedDate,
        DocumentDetailUrgency urgency, string? counterparty, string? summary, DateOnly today)
    {
        number = string.IsNullOrWhiteSpace(number) ? null : number.Trim();
        // TN-12: loại đánh số tự động / không đánh số → số do hệ thống cấp lúc phát hành hoặc để trống; bỏ số nhập tay (trừ văn bản đến – số gốc).
        if (direction != DocumentDetailDirection.Incoming && type.NumberMode != DocumentTypeNumberMode.Manual) number = null;
        Sequence = null;
        IssuerDepartmentId = null;
        Guard.Against(direction == DocumentDetailDirection.Incoming && (number is null || documentDate is null || string.IsNullOrWhiteSpace(counterparty)),
            RegistryErrors.IncomingIncomplete);
        Guard.Against(number is not null && documentDate is null, RegistryErrors.NumberNeedsDate);
        Guard.Against(receivedDate is not null && documentDate is not null && receivedDate < documentDate, RegistryErrors.ReceivedBeforeDocument);
        DocumentTypeId = type.Id;
        DepartmentId = Guard.Required(departmentId, "departmentId");
        Direction = direction;
        Number = Guard.Optional(number, "number", 50);
        BookYear = number is null ? null : documentDate!.Value.Year;
        DocumentDate = documentDate;
        ReceivedDate = direction == DocumentDetailDirection.Incoming ? receivedDate ?? today : receivedDate;
        Urgency = urgency;
        Counterparty = Guard.Optional(counterparty?.Trim(), "counterparty", 255);
        Summary = Guard.Optional(summary?.Trim(), "summary", 2000);
        RetentionUntil = type.RetentionYears is { } years ? (documentDate ?? today).AddYears(years) : null;
    }

    /// <summary>
    /// LN-C15 (chốt 2026-12-12): văn bản này thay thế văn bản cũ <paramref name="replacedDocumentId"/> (null = bỏ liên kết). Không tự thay thế chính mình.
    /// Phát hành văn bản này thì văn bản cũ tự chuyển Bị thay thế (tầng ứng dụng, cùng giao dịch).
    /// </summary>
    public void SetReplaces(Guid? replacedDocumentId)
    {
        Guard.Against(replacedDocumentId is { } old && (old == Guid.Empty || old == DocumentId), RegistryErrors.ReplacesSelf);
        ReplacesDocumentId = replacedDocumentId;
    }

    /// <summary>Ghi nơi đính kèm đã tạo văn bản (TN-12) – văn bản tạo từ biểu mẫu nghiệp vụ được tự phát hành sau khi duyệt.</summary>
    public void MarkAttachment(string context) => AttachmentContext = Guard.Required(context, "context", 50);

    /// <summary>
    /// Cấp số tự động lúc phát hành (TN-12): số thứ tự trong sổ của đơn vị ban hành (đơn vị ban hành × năm, chung mọi loại và hướng), năm sổ = năm của
    /// ngày văn bản (trống → ngày phát hành). Gọi trong khóa cấp số theo sổ; chỉ mục duy nhất của sổ chặn trùng nếu khóa bị vượt.
    /// </summary>
    public void AssignNumber(Guid? issuerDepartmentId, int sequence, string number, DateOnly issuedOn)
    {
        Guard.Against(Number is not null, RegistryErrors.NumberAlreadyAssigned);
        Guard.Against(sequence < 1, RegistryErrors.NumberAlreadyAssigned);
        DocumentDate ??= issuedOn;
        IssuerDepartmentId = issuerDepartmentId;
        Sequence = sequence;
        Number = Guard.Required(number, "number", 50);
        BookYear = DocumentDate.Value.Year;
    }
}

/// <summary>
/// Mẫu số văn bản (TN-12, NĐ 30/2020): {so} số thứ tự (bắt buộc), {nam} năm 4 chữ số, {thang} tháng 2 chữ số, {ky_hieu} ký hiệu loại,
/// {co_quan} ký hiệu đơn vị ban hành (bệnh viện → "Chữ viết tắt trong ký hiệu" ở Cấu hình; phòng-khoa → mã đơn vị), {don_vi_soan} mã đơn vị soạn thảo
/// (đơn vị quản lý của văn bản). Ví dụ "{so}/{ky_hieu}-{co_quan}" → "12/QĐ-BVHN"; "{so}/{ky_hieu}-{co_quan}-{don_vi_soan}" → "12/QĐ-BVHN-TCCB".
/// Chữ ngoài dấu ngoặc giữ nguyên; token lạ → mẫu không hợp lệ.
/// </summary>
public static class DocumentNumberPattern
{
    private static readonly string[] Tokens = ["{so}", "{nam}", "{thang}", "{ky_hieu}", "{co_quan}", "{don_vi_soan}"];

    public static bool Uses(string pattern, string token) => pattern.Contains(token, StringComparison.Ordinal);

    public static bool IsValid(string pattern)
    {
        if (pattern.Length > 100 || !pattern.Contains("{so}", StringComparison.Ordinal)) return false;
        var rest = pattern;
        foreach (var token in Tokens) rest = rest.Replace(token, "", StringComparison.Ordinal);
        return !rest.Contains('{') && !rest.Contains('}');
    }

    public static string Render(string pattern, int sequence, DateOnly date, string symbol, string? issuerSymbol, string? draftingCode) =>
        pattern.Replace("{so}", sequence.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{nam}", date.Year.ToString("0000", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{thang}", date.Month.ToString("00", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{ky_hieu}", symbol, StringComparison.Ordinal)
            .Replace("{co_quan}", issuerSymbol ?? "", StringComparison.Ordinal)
            .Replace("{don_vi_soan}", draftingCode ?? "", StringComparison.Ordinal);
}

/// <summary>Mặc định tải tệp đính kèm theo nơi đính kèm (TN-12). Mã nơi đính kèm thuộc danh mục cố định <see cref="AttachmentContexts"/>.</summary>
public sealed partial class DocumentAttachmentProfile
{
    public static DocumentAttachmentProfile Create(Guid companyId, string context, DocumentType type, DocumentAttachmentProfileDirection direction, string nameTemplate)
    {
        Guard.Against(!AttachmentContexts.All.Contains(context), RegistryErrors.ContextUnknown);
        var profile = new DocumentAttachmentProfile { CompanyId = Guard.Required(companyId, "companyId"), Context = context, Status = DocumentAttachmentProfileStatus.Active };
        profile.Update(type, direction, nameTemplate);
        return profile;
    }

    public void Update(DocumentType type, DocumentAttachmentProfileDirection direction, string nameTemplate)
    {
        Guard.Against(!type.IsActive, RegistryErrors.TypeInactive);
        DocumentTypeId = type.Id;
        Direction = direction;
        NameTemplate = Guard.Required(nameTemplate, "nameTemplate", 200).Trim();
    }

    public void SetActive(bool active) => Status = active ? DocumentAttachmentProfileStatus.Active : DocumentAttachmentProfileStatus.Inactive;

    public bool IsActive => Status == DocumentAttachmentProfileStatus.Active;
}

/// <summary>Các nơi trong biểu mẫu nghiệp vụ có ô chọn văn bản (web: DocumentSelect context=…).</summary>
public static class AttachmentContexts
{
    public static readonly IReadOnlyList<string> All =
    [
        "HR.Contract", "HR.Decision", "HR.OnboardingTask", "HR.OffboardingTask", "CER.Credential", "TRN.CourseResult", "TRN.CommitmentSigned",
        "TRN.CommitmentCollection", "PUR.SupplierRating", "PUR.OrderContract", "PUR.OrderAcceptance", "PUR.Quotation", "INV.StockCount",
        "PRJ.MilestoneAcceptance",
    ];
}

public sealed partial class DocumentAssignment
{
    public static DocumentAssignment Create(Guid companyId, Guid documentId, Guid? employeeId, Guid? departmentId, string instruction, DateOnly? dueDate,
        DateOnly today)
    {
        Guard.Against((employeeId is null) == (departmentId is null), RegistryErrors.OneTarget);
        Guard.Against(dueDate is not null && dueDate < today, RegistryErrors.DueInPast);
        var assignment = new DocumentAssignment
        {
            CompanyId = Guard.Required(companyId, "companyId"), DocumentId = Guard.Required(documentId, "documentId"), EmployeeId = employeeId,
            DepartmentId = departmentId, Instruction = Guard.Required(instruction, "instruction", 2000).Trim(), DueDate = dueDate,
            Status = DocumentAssignmentStatus.Open,
        };
        // B4 (SQ11, AC08): thông báo người được giao ghi qua Outbox cùng giao dịch – lưu lỗi thì không có thông báo mồ côi, lưu được thì không mất thông báo.
        assignment.Raise(new DocumentAssigned(documentId, employeeId, departmentId));
        return assignment;
    }

    public bool IsOverdue(DateOnly today) => Status == DocumentAssignmentStatus.Open && DueDate is { } due && due < today;

    public void Complete(string result, Guid userId, DateTimeOffset now)
    {
        Guard.Against(Status != DocumentAssignmentStatus.Open, RegistryErrors.AssignmentClosed);
        Result = Guard.Required(result, "result", 2000).Trim();
        CompletedByUserId = userId;
        CompletedAt = now;
        Status = DocumentAssignmentStatus.Done;
    }

    public void Cancel(string reason)
    {
        Guard.Against(Status != DocumentAssignmentStatus.Open, RegistryErrors.AssignmentClosed);
        Result = Guard.Required(reason, "reason", 2000).Trim();
        Status = DocumentAssignmentStatus.Cancelled;
    }
}

public sealed partial class DocumentReadRequirement
{
    public static DocumentReadRequirement Create(Guid companyId, Guid documentId, Guid versionId, Guid? employeeId, Guid? departmentId, DateOnly? dueDate)
    {
        Guard.Against((employeeId is null) == (departmentId is null), RegistryErrors.OneTarget);
        var requirement = new DocumentReadRequirement
        {
            CompanyId = Guard.Required(companyId, "companyId"), DocumentId = Guard.Required(documentId, "documentId"),
            DocumentVersionId = Guard.Required(versionId, "documentVersionId"), EmployeeId = employeeId, DepartmentId = departmentId, DueDate = dueDate,
            Status = DocumentReadRequirementStatus.Open,
        };
        // B4 (AC08 "Giao xử lý hoặc xác nhận đã đọc"): thông báo qua Outbox cùng giao dịch.
        requirement.Raise(new DocumentReadRequested(documentId, versionId, employeeId, departmentId));
        return requirement;
    }

    public void Cancel() => Status = DocumentReadRequirementStatus.Cancelled;
}

/// <summary>Giao xử lý văn bản (FR-DOC-003). Mã việc giao = nguồn của sự kiện Outbox. Worker báo người/đơn vị được giao (B4).</summary>
public sealed record DocumentAssigned(Guid DocumentId, Guid? EmployeeId, Guid? DepartmentId) : DomainEvent;

/// <summary>Yêu cầu xác nhận đã đọc một phiên bản (FR-DOC-008). Mã yêu cầu = nguồn của sự kiện Outbox. Worker báo người phải đọc (B4).</summary>
public sealed record DocumentReadRequested(Guid DocumentId, Guid DocumentVersionId, Guid? EmployeeId, Guid? DepartmentId) : DomainEvent;

public static class RegistryErrors
{
    public static readonly Error RetentionInvalid = Error.Validation("retentionYears", "Thời hạn lưu từ 1 đến 100 năm (để trống nếu lưu vĩnh viễn).");
    public static readonly Error IncomingIncomplete = Error.Validation("number", "Văn bản đến cần số, ngày văn bản và nơi gửi.");
    public static readonly Error NumberNeedsDate = Error.Validation("documentDate", "Có số văn bản thì cần ngày văn bản (để xác định năm của sổ).");
    public static readonly Error ReceivedBeforeDocument = Error.Validation("receivedDate", "Ngày đến không được trước ngày văn bản.");
    public static readonly Error NumberTaken = Error.Conflict("DOC_NUMBER_TAKEN", "Số văn bản đã có trong sổ của loại này năm nay.");
    public static readonly Error OutgoingNeedsNumber = Error.BusinessRule("DOC_NUMBER_REQUIRED", "Văn bản đi cần số và ngày văn bản trước khi phát hành.");
    public static readonly Error TypeInactive = Error.Validation("documentTypeId", "Loại văn bản đã ngừng sử dụng.");
    public static readonly Error OneTarget = Error.Validation("employeeId", "Chọn một nhân viên hoặc một đơn vị.");
    public static readonly Error DueInPast = Error.Validation("dueDate", "Hạn không được trước hôm nay.");
    public static readonly Error PatternRequired = Error.Validation("numberPattern", "Đánh số tự động cần mẫu số, vd {so}/{ky_hieu}.");
    public static readonly Error PatternInvalid = Error.Validation("numberPattern", "Mẫu số phải có {so} và chỉ dùng {so}, {nam}, {thang}, {ky_hieu}, {co_quan}, {don_vi_soan}.");
    public static readonly Error NumberAlreadyAssigned = Error.Conflict("DOC_NUMBER_ASSIGNED", "Văn bản đã có số.");
    public static readonly Error ContextUnknown = Error.Validation("context", "Nơi đính kèm không có trong danh mục.");
    public static readonly Error IssuerDepartmentRequired =
        Error.Validation("issuerDepartmentId", "Chọn phòng/khoa ban hành khi đơn vị ban hành là một phòng-khoa cố định.");
    public static readonly Error IssuerSymbolMissing = Error.Validation("issuer",
        "Chưa khai ký hiệu cơ quan: vào Cấu hình hệ thống → Văn bản báo cáo → \"Chữ viết tắt trong ký hiệu\" (vd BVHN) trước khi phát hành văn bản đánh số tự động.");
    public static readonly Error ProfileMissing = Error.NotFound("DOC_ATTACHMENT_PROFILE_MISSING", "Nơi đính kèm này chưa được cấu hình.");
    public static readonly Error ProfileExists = Error.Conflict("DOC_ATTACHMENT_PROFILE_EXISTS", "Nơi đính kèm này đã có cấu hình.");
    public static readonly Error AssignmentClosed = Error.Conflict("DOC_ASSIGNMENT_CLOSED", "Việc giao xử lý đã hoàn thành hoặc đã hủy.");
    public static readonly Error NotAssignee = Error.Forbidden("DOC_NOT_ASSIGNEE", "Chỉ người hoặc đơn vị được giao mới báo kết quả.");
    public static readonly Error NoPublishedVersion = Error.BusinessRule("DOC_NO_VERSION_TO_READ", "Văn bản chưa có phiên bản tệp để yêu cầu đọc.");
    public static readonly Error NoEffectiveVersion = Error.BusinessRule("DOC_NO_EFFECTIVE_VERSION",
        "Văn bản không có phiên bản đang hiệu lực hôm nay để yêu cầu đọc.");
    public static readonly Error ReplacesSelf = Error.Validation("replacesDocumentId", "Văn bản không thể thay thế chính nó.");
    public static readonly Error ReplacedNotPublished = Error.BusinessRule("DOC_REPLACED_NOT_PUBLISHED",
        "Văn bản bị thay thế phải đang ở trạng thái Đã phát hành.");
    public static readonly Error ReplacedAlreadyLinked = Error.Conflict("DOC_REPLACED_ALREADY_LINKED",
        "Văn bản này đã được một văn bản khác chọn thay thế.");
}
