using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

/// <summary>
/// Việc tiếp nhận nhân viên mới (C2 – chốt 2026-12-12, SQ01 "Tạo việc cấp quyền và bàn giao", "Ghi việc đào tạo tiếp nhận"; AC01 "Giao đồng thời các
/// việc theo checklist"). Tự tạo khi duyệt hồ sơ/hợp đồng tiếp nhận.
/// <code>
/// Open ─người phụ trách đánh dấu xong→ Done
/// Open ─miễn (lý do, Audit_Log)→ Waived
/// </code>
/// </summary>
public sealed partial class EmployeeHiringTask
{
    private static readonly StateMachine<EmployeeHiringTaskStatus> Transitions = new StateMachine<EmployeeHiringTaskStatus>("HR_HIRING_TASK")
        .Allow(EmployeeHiringTaskStatus.Open, EmployeeHiringTaskStatus.Done, EmployeeHiringTaskStatus.Waived);

    /// <param name="notifyUserIds">Người nhận thông báo (người phụ trách và người cùng thẩm quyền) – gửi qua Outbox sau khi lưu.</param>
    public static EmployeeHiringTask Create(Guid companyId, Guid employeeId, Guid ownerUserId, EmployeeHiringTaskType type, DateOnly? dueDate,
        IReadOnlyCollection<Guid> notifyUserIds)
    {
        var task = new EmployeeHiringTask
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            OwnerUserId = Guard.Required(ownerUserId, "ownerUserId"),
            Type = type,
            DueDate = dueDate,
            Status = EmployeeHiringTaskStatus.Open,
        };
        task.Raise(new EmployeeHiringTaskAssigned(task.EmployeeId, type.ToString(), [.. notifyUserIds.Append(ownerUserId).Distinct()]));
        return task;
    }

    public bool IsOpen => Status == EmployeeHiringTaskStatus.Open;

    /// <summary>Đánh dấu xong; văn bản bằng chứng không bắt buộc (chưa có quy tắc nguồn đòi bằng chứng cho việc tiếp nhận).</summary>
    public void Complete(Guid? evidenceDocumentId)
    {
        Status = Transitions.Move(Status, EmployeeHiringTaskStatus.Done);
        EvidenceDocumentId = evidenceDocumentId;
    }

    public void Waive() => Status = Transitions.Move(Status, EmployeeHiringTaskStatus.Waived);
}

/// <summary>Outbox: báo người phụ trách việc tiếp nhận mới (thông báo nội bộ, chống trùng theo việc).</summary>
public sealed record EmployeeHiringTaskAssigned(Guid EmployeeId, string TaskType, IReadOnlyList<Guid> UserIds) : DomainEvent;

/// <summary>
/// Đóng hồ sơ bàn giao nghỉ việc (C3 – chốt 2026-12-12, SQ02 "Đủ điều kiện đóng checklist → Đóng hồ sơ bàn giao", AC01). Một lần cho mỗi quyết định
/// nghỉ việc; tạo bản ghi = bước có ghi nhật ký (Audit_Log); sự kiện Outbox khóa tài khoản (IAM) sau khi lưu.
/// </summary>
public sealed partial class OffboardingClosure
{
    public static OffboardingClosure Close(Guid companyId, Guid employeeId, Guid decisionId, string decisionNumber, DateTimeOffset closedAt, string? note)
    {
        var closure = new OffboardingClosure
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            EmployeeDecisionId = Guard.Required(decisionId, "decisionId"),
            ClosedAt = closedAt,
            Note = string.IsNullOrWhiteSpace(note) ? null : Guard.Required(note.Trim(), "note", 1000),
        };
        closure.Raise(new OffboardingClosed(employeeId, decisionId, decisionNumber));
        return closure;
    }
}

/// <summary>Outbox: hồ sơ nghỉ việc đã đóng → khóa mọi tài khoản đang hoạt động của nhân viên (SQ02 "Khóa tài khoản và dấu thu hồi phiên").</summary>
public sealed record OffboardingClosed(Guid EmployeeId, Guid DecisionId, string DecisionNumber) : DomainEvent;

public static class HiringAndClosureErrors
{
    public static readonly Error ClosureNoDecision = Error.BusinessRule("HR_OFFBOARDING_NO_DECISION",
        "Nhân viên chưa có quyết định nghỉ việc đã duyệt: không có hồ sơ bàn giao để đóng (SQ02).");

    public static readonly Error ClosureAlreadyClosed = Error.Conflict("HR_OFFBOARDING_CLOSED", "Hồ sơ bàn giao nghỉ việc đã đóng.");

    public static readonly Error ClosureOpenTasks = Error.BusinessRule("HR_OFFBOARDING_OPEN_TASKS",
        "Còn việc bàn giao chưa xong: hoàn thành hoặc miễn trước khi đóng hồ sơ (SQ02, AC01).");

    public static readonly Error ClosureEquipmentHeld = Error.BusinessRule("HR_OFFBOARDING_EQUIPMENT_HELD",
        "Nhân viên còn thiết bị chưa thu hồi: không đóng được hồ sơ nghỉ việc (C3).");

    public static readonly Error ClosureAdvanceOutstanding = Error.BusinessRule("HR_OFFBOARDING_ADVANCE_OUTSTANDING",
        "Nhân viên còn tạm ứng chưa quyết toán: không đóng được hồ sơ nghỉ việc (C3).");
}
