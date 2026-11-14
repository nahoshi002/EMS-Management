using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Documents.Domain;

// Hoàn thiện DOC (chốt 2026-11-14): danh mục loại, thông tin văn bản đến/đi theo đơn vị + loại (FR-DOC-001), hạn lưu (FR-DOC-007), giao xử lý (FR-DOC-003),
// yêu cầu xác nhận đã đọc theo phiên bản (FR-DOC-008).

public sealed partial class DocumentType
{
    public static DocumentType Create(Guid companyId, string code, string name, string symbol, int? retentionYears)
    {
        var type = new DocumentType { CompanyId = Guard.Required(companyId, "companyId"), Code = Guard.Required(code, "code", 30).Trim(), Status = DocumentTypeStatus.Active };
        type.Update(name, symbol, retentionYears);
        return type;
    }

    public void Update(string name, string symbol, int? retentionYears)
    {
        Guard.Against(retentionYears is < 1 or > 100, RegistryErrors.RetentionInvalid);
        Name = Guard.Required(name, "name", 200).Trim();
        Symbol = Guard.Required(symbol, "symbol", 20).Trim();
        RetentionYears = retentionYears;
    }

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
}

public sealed partial class DocumentAssignment
{
    public static DocumentAssignment Create(Guid companyId, Guid documentId, Guid? employeeId, Guid? departmentId, string instruction, DateOnly? dueDate,
        DateOnly today)
    {
        Guard.Against((employeeId is null) == (departmentId is null), RegistryErrors.OneTarget);
        Guard.Against(dueDate is not null && dueDate < today, RegistryErrors.DueInPast);
        return new DocumentAssignment
        {
            CompanyId = Guard.Required(companyId, "companyId"), DocumentId = Guard.Required(documentId, "documentId"), EmployeeId = employeeId,
            DepartmentId = departmentId, Instruction = Guard.Required(instruction, "instruction", 2000).Trim(), DueDate = dueDate,
            Status = DocumentAssignmentStatus.Open,
        };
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
        return new DocumentReadRequirement
        {
            CompanyId = Guard.Required(companyId, "companyId"), DocumentId = Guard.Required(documentId, "documentId"),
            DocumentVersionId = Guard.Required(versionId, "documentVersionId"), EmployeeId = employeeId, DepartmentId = departmentId, DueDate = dueDate,
            Status = DocumentReadRequirementStatus.Open,
        };
    }

    public void Cancel() => Status = DocumentReadRequirementStatus.Cancelled;
}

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
    public static readonly Error AssignmentClosed = Error.Conflict("DOC_ASSIGNMENT_CLOSED", "Việc giao xử lý đã hoàn thành hoặc đã hủy.");
    public static readonly Error NotAssignee = Error.Forbidden("DOC_NOT_ASSIGNEE", "Chỉ người hoặc đơn vị được giao mới báo kết quả.");
    public static readonly Error NoPublishedVersion = Error.BusinessRule("DOC_NO_VERSION_TO_READ", "Văn bản chưa có phiên bản tệp để yêu cầu đọc.");
}
