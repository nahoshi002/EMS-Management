using System.Text.Json;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

/// <summary>Trường nhân viên được tự đề nghị sửa (FR-HR-008 – chốt 2026-11-13). Ngày vào làm, mã, phân công do nhân sự quản lý.</summary>
public static class ChangeFields
{
    public const string Name = "Name";
    public const string BirthDate = "BirthDate";
    public const string Email = "Email";
    public const string Phone = "Phone";
    public const string IdentityNumber = "IdentityNumber";

    /// <summary>Tài khoản nhận lương (bước 7 – 2026-12-06): chỉ lập qua đề nghị riêng (không tự nhập ở đề nghị thường), luôn cần chứng từ.</summary>
    public const string BankAccount = "BankAccount";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Name, BirthDate, Email, Phone, IdentityNumber };

    /// <summary>Sửa thông tin giấy tờ cần chứng từ DOC; email/điện thoại chỉ cần lý do (chốt 2026-11-13).</summary>
    public static readonly IReadOnlySet<string> NeedEvidence = new HashSet<string> { Name, BirthDate, IdentityNumber, BankAccount };
}

/// <summary>Một trường đổi: giá trị cũ (chốt lại lúc duyệt) và giá trị mới, dạng chuỗi (ngày: yyyy-MM-dd; trống = xóa).</summary>
public sealed record ChangeItem(string Field, string? OldValue, string? NewValue);

/// <summary>
/// Đề nghị sửa thông tin cá nhân (FR-HR-008, UAT-024 – chốt 2026-11-13, bảng mở rộng).
/// <code>
/// Draft ─trình SYS (đủ chứng từ)→ Pending_Approval ─duyệt→ Approved (áp vào hồ sơ gốc, lưu giá trị cũ) ; ─trả/từ chối→ Draft ; Draft ─hủy→ Cancelled
/// </code>
/// </summary>
public sealed partial class EmployeeChangeRequest
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly StateMachine<EmployeeChangeRequestStatus> Transitions = new StateMachine<EmployeeChangeRequestStatus>("HR_CHANGE_REQUEST")
        .Allow(EmployeeChangeRequestStatus.Draft, EmployeeChangeRequestStatus.Pending_Approval, EmployeeChangeRequestStatus.Cancelled)
        .Allow(EmployeeChangeRequestStatus.Pending_Approval, EmployeeChangeRequestStatus.Approved, EmployeeChangeRequestStatus.Draft);

    public static EmployeeChangeRequest Create(Guid companyId, Guid employeeId, IReadOnlyList<ChangeItem> items, string reason)
    {
        var request = new EmployeeChangeRequest
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Status = EmployeeChangeRequestStatus.Draft,
        };
        request.Set(items, reason);
        return request;
    }

    public bool IsDraft => Status == EmployeeChangeRequestStatus.Draft;

    public IReadOnlyList<ChangeItem> GetItems() => JsonSerializer.Deserialize<List<ChangeItem>>(Changes, Json) ?? [];

    public bool NeedsEvidence => GetItems().Any(i => ChangeFields.NeedEvidence.Contains(i.Field));

    public void Set(IReadOnlyList<ChangeItem> items, string reason)
    {
        Guard.Against(!IsDraft, ChangeRequestErrors.Locked);
        Guard.Against(items.Count == 0, ChangeRequestErrors.NoChange);
        Guard.Against(items.Any(i => !ChangeFields.All.Contains(i.Field)), ChangeRequestErrors.FieldNotAllowed);
        Changes = JsonSerializer.Serialize(items, Json);
        Reason = Guard.Required(reason, "reason", 1000);
    }

    public void AttachEvidence(Guid documentVersionId)
    {
        Guard.Against(!IsDraft, ChangeRequestErrors.Locked);
        EvidenceDocumentVersionId = Guard.Required(documentVersionId, "documentVersionId");
    }

    public void Submit()
    {
        Guard.Against(NeedsEvidence && EvidenceDocumentVersionId is null, ChangeRequestErrors.EvidenceRequired);
        Status = Transitions.Move(Status, EmployeeChangeRequestStatus.Pending_Approval);
    }

    /// <summary>Duyệt: chốt lại giá trị cũ theo hồ sơ hiện tại lúc áp (UAT-024 "lưu giá trị cũ").</summary>
    public void Approve(IReadOnlyList<ChangeItem> appliedWithOldValues)
    {
        Changes = JsonSerializer.Serialize(appliedWithOldValues, Json);
        Status = Transitions.Move(Status, EmployeeChangeRequestStatus.Approved);
    }

    public void ReturnToDraft() => Status = Transitions.Move(Status, EmployeeChangeRequestStatus.Draft);

    public void Cancel() => Status = Transitions.Move(Status, EmployeeChangeRequestStatus.Cancelled);
}

public static class ChangeRequestErrors
{
    public static readonly Error Locked = Error.Conflict("HR_CHANGE_REQUEST_LOCKED", "Đề nghị đã trình hoặc đã kết thúc: không sửa.");

    public static readonly Error NoChange = Error.Validation("changes", "Đề nghị phải có ít nhất một trường thay đổi so với hồ sơ hiện tại.");

    public static readonly Error FieldNotAllowed = Error.Validation("changes",
        "Chỉ đề nghị sửa họ tên, ngày sinh, email, điện thoại, số CCCD (FR-HR-008).");

    public static readonly Error EvidenceRequired = Error.BusinessRule("HR_CHANGE_REQUEST_EVIDENCE_REQUIRED",
        "Sửa họ tên, ngày sinh, số CCCD hoặc tài khoản nhận lương cần chứng từ đính kèm (UAT-024).");

    public static readonly Error NoLinkedEmployee = Error.BusinessRule("HR_NO_LINKED_EMPLOYEE", "Tài khoản chưa gắn hồ sơ nhân viên.");

    public static readonly Error NotOwnRequest = Error.Forbidden("HR_NOT_OWN_REQUEST", "Chỉ người lập đề nghị mới thao tác.");

    public static readonly Error OtherPending = Error.Conflict("HR_CHANGE_REQUEST_OPEN", "Đã có đề nghị sửa thông tin chưa hoàn tất (nháp hoặc chờ duyệt).");
}
