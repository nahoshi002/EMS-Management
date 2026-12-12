using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Projects.Domain;

/// <summary>
/// Dự án, đề án (FR-PRJ-001, AC10). Đề xuất (Draft) chỉ chuyển thực hiện (Active) khi kế hoạch gốc (phiên bản 1) được duyệt qua SYS; thời hạn của dự án
/// đang thực hiện chỉ đổi khi phiên bản kế hoạch mới được duyệt (FR-PRJ-005). Đóng dự án qua duyệt (FR-PRJ-007) – hoàn thành công việc không tự đóng.
/// <code>Draft ─duyệt bản 1→ Active ─duyệt đóng→ Closed ; Draft → Cancelled</code>
/// </summary>
public sealed partial class Project
{
    public static Project Create(Guid companyId, string code, string name, Guid ownerUserId, DateOnly startDate, DateOnly? endDate)
    {
        var project = new Project
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            Status = ProjectStatus.Draft,
            BaselineVersion = 0, // chưa có kế hoạch gốc được duyệt
        };
        project.Rename(name);
        project.SetOwner(ownerUserId);
        project.SetPlannedDates(startDate, endDate);
        return project;
    }

    public bool IsDraft => Status == ProjectStatus.Draft;

    public bool IsActive => Status == ProjectStatus.Active;

    /// <summary>Còn lập/sửa kế hoạch công việc được (đề xuất hoặc đang thực hiện).</summary>
    public bool IsOpen => Status is ProjectStatus.Draft or ProjectStatus.Active;

    public void Rename(string name)
    {
        Guard.Against(!IsOpen, ProjectErrors.ProjectNotOpen);
        Name = Guard.Required(name, "name", 200);
    }

    /// <summary>Chủ trì là một phần của đề xuất (FR-PRJ-001): chỉ đổi khi còn là đề xuất.</summary>
    public void SetOwner(Guid ownerUserId)
    {
        Guard.Against(!IsDraft, ProjectErrors.ProjectNotDraft);
        OwnerUserId = Guard.Required(ownerUserId, "ownerUserId");
    }

    /// <summary>Thời hạn của đề xuất (theo bản kế hoạch nháp 1).</summary>
    public void SetPlannedDates(DateOnly startDate, DateOnly? endDate)
    {
        Guard.Against(!IsDraft, ProjectErrors.ProjectNotDraft);
        Guard.Against(endDate < startDate, ProjectErrors.PeriodInvalid);
        StartDate = startDate;
        EndDate = endDate;
    }

    /// <summary>Áp phiên bản kế hoạch vừa duyệt: bản 1 chuyển đề xuất sang thực hiện.</summary>
    public void ApplyBaseline(int version, DateOnly startDate, DateOnly? endDate)
    {
        Guard.Against(!IsOpen || version != BaselineVersion + 1, ProjectErrors.BaselineOutOfSequence);
        Guard.Against(endDate < startDate, ProjectErrors.PeriodInvalid);
        Guard.Against(version == 1 != IsDraft, ProjectErrors.BaselineOutOfSequence);
        StartDate = startDate;
        EndDate = endDate;
        BaselineVersion = version;
        Status = ProjectStatus.Active;
    }

    public void Close()
    {
        Guard.Against(!IsActive, ProjectErrors.ProjectNotActive);
        Status = ProjectStatus.Closed;
    }

    public void Cancel()
    {
        Guard.Against(!IsDraft, ProjectErrors.ProjectNotDraft);
        Status = ProjectStatus.Cancelled;
    }
}

/// <summary>
/// Phiên bản kế hoạch (bảng mở rộng, FR-PRJ-001/005 – chốt 2026-11-12). Mỗi dự án có tối đa một bản đang soạn/trình; bản duyệt trước chuyển Superseded
/// nhưng giữ nguyên để so sánh. Từ phiên bản 2 bắt buộc lý do thay đổi.
/// <code>Draft ─trình→ Submitted ─duyệt→ Approved ─bản sau duyệt→ Superseded ; Submitted ─từ chối/trả/hủy quy trình→ Draft ; Draft → Cancelled</code>
/// </summary>
public sealed partial class ProjectBaseline
{
    public static ProjectBaseline CreateDraft(Guid companyId, Guid projectId, int versionNumber, ProjectPlanContent content, string planSnapshot)
    {
        Guard.Against(versionNumber < 1, ProjectErrors.BaselineOutOfSequence);
        var baseline = new ProjectBaseline
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ProjectId = Guard.Required(projectId, "projectId"),
            VersionNumber = versionNumber,
            Status = ProjectBaselineStatus.Draft,
        };
        baseline.Set(content, planSnapshot);
        return baseline;
    }

    public bool IsDraft => Status == ProjectBaselineStatus.Draft;

    /// <summary>Đang soạn hoặc đang trình (chưa có kết quả).</summary>
    public bool IsPending => Status is ProjectBaselineStatus.Draft or ProjectBaselineStatus.Submitted;

    public void Set(ProjectPlanContent content, string planSnapshot)
    {
        Guard.Against(!IsDraft, ProjectErrors.BaselineNotDraft);
        Guard.Against(content.EndDate < content.StartDate, ProjectErrors.PeriodInvalid);
        Guard.Against(content.BudgetAmount < 0, ProjectErrors.BudgetNegative);
        Guard.Against(content.BudgetAmount is not null && string.IsNullOrWhiteSpace(content.CurrencyCode), ProjectErrors.CurrencyRequired);
        Objective = Guard.Required(content.Objective, "objective", 2000);
        Scope = Guard.Required(content.Scope, "scope", 4000);
        Deliverables = Guard.Required(content.Deliverables, "deliverables", 4000);
        StartDate = content.StartDate;
        EndDate = content.EndDate;
        BudgetAmount = content.BudgetAmount;
        CurrencyCode = content.BudgetAmount is null ? null : Currency.Normalize(content.CurrencyCode);
        ChangeReason = Guard.Optional(content.ChangeReason, "changeReason", 1000);
        Guard.Against(VersionNumber > 1 && ChangeReason is null, ProjectErrors.ChangeReasonRequired);
        PlanSnapshot = Guard.Required(planSnapshot, "planSnapshot", int.MaxValue);
    }

    /// <summary>Trình: chụp kèm hạn công việc hiện tại vào <see cref="PlanSnapshot"/> (BR-WF-01 – duyệt gắn đúng nội dung đã trình).</summary>
    public void Submit(string planSnapshot)
    {
        Guard.Against(!IsDraft, ProjectErrors.BaselineNotDraft);
        PlanSnapshot = Guard.Required(planSnapshot, "planSnapshot", int.MaxValue);
        Status = ProjectBaselineStatus.Submitted;
    }

    public void BackToDraft()
    {
        Guard.Against(Status != ProjectBaselineStatus.Submitted, ProjectErrors.BaselineNotSubmitted);
        Status = ProjectBaselineStatus.Draft;
    }

    /// <param name="planSnapshot">Ảnh chụp đã trình, bổ sung mã của mốc mới tạo khi áp kế hoạch (để so sánh phiên bản sau).</param>
    public void Approve(DateTimeOffset at, string planSnapshot)
    {
        Guard.Against(Status != ProjectBaselineStatus.Submitted, ProjectErrors.BaselineNotSubmitted);
        PlanSnapshot = Guard.Required(planSnapshot, "planSnapshot", int.MaxValue);
        Status = ProjectBaselineStatus.Approved;
        ApprovedAt = at;
    }

    public void Supersede()
    {
        Guard.Against(Status != ProjectBaselineStatus.Approved, ProjectErrors.BaselineOutOfSequence);
        Status = ProjectBaselineStatus.Superseded;
    }

    public void Cancel()
    {
        Guard.Against(!IsDraft, ProjectErrors.BaselineNotDraft);
        Status = ProjectBaselineStatus.Cancelled;
    }
}

/// <summary>Nội dung đề xuất/thay đổi do người lập nhập (mốc nằm trong ảnh chụp kế hoạch).</summary>
public sealed record ProjectPlanContent(string Objective, string Scope, string Deliverables, DateOnly StartDate, DateOnly? EndDate, decimal? BudgetAmount,
    string? CurrencyCode, string? ChangeReason);

/// <summary>
/// Công việc và người chịu trách nhiệm (FR-PRJ-002/003). Hoàn thành không đồng nghĩa nghiệm thu (FR-PRJ-007).
/// <code>Not_Started ─tiến độ &gt; 0→ In_Progress ─hoàn thành→ Completed ─mở lại→ In_Progress ; mở → Cancelled</code>
/// </summary>
public sealed partial class ProjectTask
{
    public static ProjectTask Create(Guid companyId, Guid projectId, Guid? parentTaskId, string name, Guid ownerUserId, DateTimeOffset? dueAt)
    {
        var task = new ProjectTask
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ProjectId = Guard.Required(projectId, "projectId"),
            Status = ProjectTaskStatus.Not_Started,
            Progress = 0,
        };
        task.Set(parentTaskId, name, ownerUserId, dueAt);
        return task;
    }

    public bool IsClosed => Status is ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled;

    public bool IsFinished => Status == ProjectTaskStatus.Completed;

    public void Set(Guid? parentTaskId, string name, Guid ownerUserId, DateTimeOffset? dueAt)
    {
        Guard.Against(IsClosed, ProjectErrors.TaskClosed);
        Guard.Against(parentTaskId == Id && Id != Guid.Empty, ProjectErrors.TaskParentCycle);
        ParentTaskId = parentTaskId;
        Name = Guard.Required(name, "name", 300);
        OwnerUserId = Guard.Required(ownerUserId, "ownerUserId");
        DueAt = dueAt;
    }

    public void SetProgress(decimal progress)
    {
        Guard.Against(IsClosed, ProjectErrors.TaskClosed);
        Guard.Against(progress is < 0 or > 100, ProjectErrors.ProgressInvalid);
        Progress = progress;
        Status = progress > 0 ? ProjectTaskStatus.In_Progress : ProjectTaskStatus.Not_Started;
    }

    public void Complete()
    {
        Guard.Against(IsClosed, ProjectErrors.TaskClosed);
        Progress = 100;
        Status = ProjectTaskStatus.Completed;
    }

    public void Reopen()
    {
        Guard.Against(Status != ProjectTaskStatus.Completed, ProjectErrors.TaskNotCompleted);
        Status = ProjectTaskStatus.In_Progress;
    }

    public void Cancel()
    {
        Guard.Against(IsClosed, ProjectErrors.TaskClosed);
        Status = ProjectTaskStatus.Cancelled;
    }
}

/// <summary>Phụ thuộc trước–sau (NV-08, bảng mở rộng – chốt 2026-11-12). Gỡ = Removed (không xóa cứng).</summary>
public sealed partial class ProjectTaskDependency
{
    public static ProjectTaskDependency Create(Guid companyId, Guid predecessorTaskId, Guid successorTaskId)
    {
        Guard.Against(predecessorTaskId == successorTaskId, ProjectErrors.DependencyCycle);
        return new ProjectTaskDependency
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PredecessorTaskId = Guard.Required(predecessorTaskId, "predecessorTaskId"),
            SuccessorTaskId = Guard.Required(successorTaskId, "successorTaskId"),
            Type = ProjectTaskDependencyType.Finish_To_Start,
            Status = ProjectTaskDependencyStatus.Active,
        };
    }

    public bool IsActive => Status == ProjectTaskDependencyStatus.Active;

    public void Remove()
    {
        Guard.Against(!IsActive, ProjectErrors.DependencyNotActive);
        Status = ProjectTaskDependencyStatus.Removed;
    }
}

/// <summary>Cập nhật công việc chỉ thêm (FR-PRJ-003, bảng mở rộng): tiến độ, trao đổi, vướng mắc, giải quyết vướng mắc.</summary>
public sealed partial class ProjectTaskUpdate
{
    public static ProjectTaskUpdate Create(Guid companyId, Guid taskId, ProjectTaskUpdateKind kind, decimal? progress, string? note, Guid? relatedUpdateId)
    {
        Guard.Against(kind == ProjectTaskUpdateKind.Progress != progress is not null, ProjectErrors.UpdateInvalid);
        Guard.Against(progress is < 0 or > 100, ProjectErrors.ProgressInvalid);
        Guard.Against(kind == ProjectTaskUpdateKind.Issue_Resolved != relatedUpdateId is not null, ProjectErrors.UpdateInvalid);
        var text = Guard.Optional(note, "note", 2000);
        Guard.Against(kind is ProjectTaskUpdateKind.Comment or ProjectTaskUpdateKind.Issue && text is null, ProjectErrors.NoteRequired);
        return new ProjectTaskUpdate
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ProjectTaskId = Guard.Required(taskId, "taskId"),
            Kind = kind,
            Progress = progress,
            Note = text,
            RelatedUpdateId = relatedUpdateId,
        };
    }
}

/// <summary>
/// Mốc và sản phẩm nghiệm thu (FR-PRJ-007). Tạo/đổi hạn/hủy chỉ theo phiên bản kế hoạch được duyệt; nghiệm thu qua SYS kèm tài liệu bằng chứng.
/// <code>Planned ─trình→ Submitted ─duyệt→ Accepted ; Submitted ─từ chối/trả→ Planned ; Planned ─bản kế hoạch bỏ mốc→ Cancelled</code>
/// </summary>
public sealed partial class ProjectMilestone
{
    public static ProjectMilestone Create(Guid companyId, Guid projectId, string name, DateOnly dueDate) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ProjectId = Guard.Required(projectId, "projectId"),
            Name = Guard.Required(name, "name", 200),
            DueDate = dueDate,
            Status = ProjectMilestoneStatus.Planned,
        };

    public bool IsPlanned => Status == ProjectMilestoneStatus.Planned;

    /// <summary>Đã kết thúc theo nghĩa đóng dự án: đã nghiệm thu hoặc đã bỏ theo kế hoạch duyệt.</summary>
    public bool IsSettled => Status is ProjectMilestoneStatus.Accepted or ProjectMilestoneStatus.Cancelled;

    public void Replan(string name, DateOnly dueDate)
    {
        Guard.Against(!IsPlanned, ProjectErrors.MilestoneNotPlanned);
        Name = Guard.Required(name, "name", 200);
        DueDate = dueDate;
    }

    public void Submit(Guid documentId, string conclusion)
    {
        Guard.Against(!IsPlanned, ProjectErrors.MilestoneNotPlanned);
        DocumentId = Guard.Required(documentId, "documentId");
        AcceptanceResult = Guard.Required(conclusion, "conclusion", 100);
        Status = ProjectMilestoneStatus.Submitted;
    }

    public void Accept()
    {
        Guard.Against(Status != ProjectMilestoneStatus.Submitted, ProjectErrors.MilestoneNotSubmitted);
        Status = ProjectMilestoneStatus.Accepted;
    }

    /// <summary>Từ chối/trả bổ sung: về Planned, bỏ kết luận đề nghị (lịch sử ở Workflow_Task và Audit_Log).</summary>
    public void Return()
    {
        Guard.Against(Status != ProjectMilestoneStatus.Submitted, ProjectErrors.MilestoneNotSubmitted);
        AcceptanceResult = null;
        Status = ProjectMilestoneStatus.Planned;
    }

    public void Cancel()
    {
        Guard.Against(!IsPlanned, ProjectErrors.MilestoneNotPlanned);
        Status = ProjectMilestoneStatus.Cancelled;
    }
}

/// <summary>
/// Thời gian phân bổ vào công việc (FR-PRJ-004, chốt 2026-11-12): nhân viên ghi, người phụ trách công việc hoặc chủ dự án duyệt. Đại lượng riêng,
/// không cộng vào giờ hiện diện hay lương (BR-TIME-02). Đã duyệt không sửa.
/// <code>Draft ─trình→ Submitted ─duyệt→ Approved ; Submitted ─trả lại→ Draft ; Draft → Cancelled</code>
/// </summary>
public sealed partial class Timesheet
{
    /// <summary>Một ngày có 1.440 phút: tổng phút một người một ngày không vượt.</summary>
    public const int MinutesPerDay = 1440;

    public static Timesheet Create(Guid companyId, Guid taskId, Guid employeeId, DateOnly workDate, int minutes)
    {
        var timesheet = new Timesheet
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ProjectTaskId = Guard.Required(taskId, "taskId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Status = TimesheetStatus.Draft,
        };
        timesheet.Set(workDate, minutes);
        return timesheet;
    }

    public bool IsDraft => Status == TimesheetStatus.Draft;

    /// <summary>Tính vào tổng phút trong ngày (chưa hủy).</summary>
    public bool Counts => Status != TimesheetStatus.Cancelled;

    public void Set(DateOnly workDate, int minutes)
    {
        Guard.Against(!IsDraft, ProjectErrors.TimesheetNotDraft);
        Guard.Against(minutes is <= 0 or > MinutesPerDay, ProjectErrors.MinutesInvalid);
        WorkDate = workDate;
        Minutes = minutes;
    }

    public void Submit()
    {
        Guard.Against(!IsDraft, ProjectErrors.TimesheetNotDraft);
        Status = TimesheetStatus.Submitted;
    }

    public void Approve()
    {
        Guard.Against(Status != TimesheetStatus.Submitted, ProjectErrors.TimesheetNotSubmitted);
        Status = TimesheetStatus.Approved;
    }

    public void Return()
    {
        Guard.Against(Status != TimesheetStatus.Submitted, ProjectErrors.TimesheetNotSubmitted);
        Status = TimesheetStatus.Draft;
    }

    public void Cancel()
    {
        Guard.Against(!IsDraft, ProjectErrors.TimesheetNotDraft);
        Status = TimesheetStatus.Cancelled;
    }
}

/// <summary>Đơn giá nhân công theo chức danh (bảng mở rộng, FR-PRJ-006 – chốt 2026-11-12), hiệu lực [Từ, Đến] tính cả ngày cuối.</summary>
public sealed partial class ProjectLaborRate
{
    public static ProjectLaborRate Create(Guid companyId, Guid positionId, decimal hourlyRate, string currencyCode, DateOnly effectiveFrom)
    {
        Guard.Against(hourlyRate <= 0, ProjectErrors.RateNotPositive);
        return new ProjectLaborRate
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PositionId = Guard.Required(positionId, "positionId"),
            HourlyRate = hourlyRate,
            CurrencyCode = Currency.Normalize(currencyCode),
            EffectiveFrom = effectiveFrom,
        };
    }

    public bool Covers(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || date <= EffectiveTo);

    public void End(DateOnly lastDay)
    {
        Guard.Against(lastDay < EffectiveFrom.AddDays(-1), ProjectErrors.RatePeriodInvalid);
        Guard.Against(EffectiveTo is { } to && to < lastDay, ProjectErrors.RatePeriodInvalid);
        EffectiveTo = lastDay;
    }
}

public static class Currency
{
    /// <summary>Mã tiền tệ 3 chữ cái (ISO 4217), viết hoa.</summary>
    public static string Normalize(string? code)
    {
        var value = Guard.Required(code, "currencyCode", 3).ToUpperInvariant();
        Guard.Against(value.Length != 3 || !value.All(char.IsAsciiLetterUpper), ProjectErrors.CurrencyInvalid);
        return value;
    }
}

public static class ProjectErrors
{
    public static readonly Error PeriodInvalid = Error.Validation("endDate", "Ngày kết thúc không trước ngày bắt đầu.");

    public static readonly Error BudgetNegative = Error.Validation("budgetAmount", "Kinh phí dự kiến không âm.");

    public static readonly Error CurrencyRequired = Error.Validation("currencyCode", "Kinh phí dự kiến cần mã tiền tệ.");

    public static readonly Error CurrencyInvalid = Error.Validation("currencyCode", "Mã tiền tệ gồm 3 chữ cái (vd VND).");

    public static readonly Error ChangeReasonRequired = Error.Validation("changeReason", "Phiên bản thay đổi phải ghi lý do và ảnh hưởng (FR-PRJ-005).");

    public static readonly Error ProjectNotOpen = Error.Conflict("PRJ_PROJECT_NOT_OPEN", "Dự án đã đóng hoặc đã hủy.");

    public static readonly Error ProjectNotDraft = Error.Conflict("PRJ_PROJECT_NOT_DRAFT",
        "Dự án đã duyệt: thời hạn, đầu ra, kinh phí đổi bằng phiên bản kế hoạch mới (FR-PRJ-005); chủ trì chỉ đổi khi còn là đề xuất.");

    public static readonly Error ProjectNotActive = Error.Conflict("PRJ_PROJECT_NOT_ACTIVE",
        "Dự án chưa chuyển thực hiện (chỉ sau khi kế hoạch gốc được duyệt – FR-PRJ-001) hoặc đã đóng.");

    public static readonly Error BaselineNotDraft = Error.Conflict("PRJ_BASELINE_NOT_DRAFT", "Phiên bản kế hoạch không ở trạng thái nháp.");

    public static readonly Error BaselineNotSubmitted = Error.Conflict("PRJ_BASELINE_NOT_SUBMITTED", "Phiên bản kế hoạch chưa trình duyệt.");

    public static readonly Error BaselineOutOfSequence = Error.Conflict("PRJ_BASELINE_OUT_OF_SEQUENCE", "Phiên bản kế hoạch không đúng thứ tự.");

    public static readonly Error BaselinePendingExists = Error.Conflict("PRJ_BASELINE_PENDING_EXISTS",
        "Dự án đã có phiên bản kế hoạch đang soạn hoặc đang trình.");

    public static readonly Error BaselineNoDraft = Error.Conflict("PRJ_BASELINE_NO_DRAFT",
        "Không có phiên bản kế hoạch nháp để trình: lập bản thay đổi trước (FR-PRJ-005).");

    public static readonly Error MilestoneLocked = Error.BusinessRule("PRJ_MILESTONE_LOCKED",
        "Mốc đã trình hoặc đã nghiệm thu: phiên bản kế hoạch không bỏ hay đổi mốc đó.");

    public static readonly Error MilestoneRequired = Error.Validation("milestones", "Kế hoạch cần ít nhất một mốc nghiệm thu (đầu ra – FR-PRJ-001).");

    public static readonly Error TaskClosed = Error.Conflict("PRJ_TASK_CLOSED", "Công việc đã hoàn thành hoặc đã hủy.");

    public static readonly Error TaskNotCompleted = Error.Conflict("PRJ_TASK_NOT_COMPLETED", "Công việc chưa hoàn thành.");

    public static readonly Error TaskParentCycle = Error.Validation("parentTaskId", "Công việc cha không được là chính nó hoặc công việc con của nó.");

    public static readonly Error TaskParentInvalid = Error.Validation("parentTaskId", "Công việc cha phải cùng dự án và chưa đóng.");

    public static readonly Error ProgressInvalid = Error.Validation("progress", "Tiến độ từ 0 đến 100 (%).");

    public static readonly Error DueChangeReasonRequired = Error.Validation("reason",
        "Dự án đang thực hiện: đổi thời hạn công việc phải ghi lý do (FR-PRJ-002).");

    public static readonly Error PredecessorNotFinished = Error.BusinessRule("PRJ_PREDECESSOR_NOT_FINISHED",
        "Công việc trước (phụ thuộc kết thúc → bắt đầu) chưa hoàn thành: chưa bắt đầu được công việc này (NV-08).");

    public static readonly Error DependencyCycle = Error.BusinessRule("PRJ_DEPENDENCY_CYCLE",
        "Phụ thuộc tạo vòng lặp giữa các công việc (FR-PRJ-002, UAT-094).");

    public static readonly Error DependencyCrossProject = Error.Validation("predecessorTaskId", "Hai công việc phụ thuộc phải cùng dự án.");

    public static readonly Error DependencyExists = Error.Conflict("PRJ_DEPENDENCY_EXISTS", "Phụ thuộc này đã có.");

    public static readonly Error DependencyNotActive = Error.Conflict("PRJ_DEPENDENCY_NOT_ACTIVE", "Phụ thuộc đã gỡ.");

    public static readonly Error UpdateInvalid = Error.Validation("kind",
        "Cập nhật tiến độ cần số %, giải quyết vướng mắc cần vướng mắc liên quan; loại khác không kèm hai trường này.");

    public static readonly Error NoteRequired = Error.Validation("note", "Trao đổi và vướng mắc cần nội dung.");

    public static readonly Error IssueNotOpen = Error.Conflict("PRJ_ISSUE_NOT_OPEN", "Vướng mắc không thuộc công việc hoặc đã được giải quyết.");

    public static readonly Error MilestoneNotPlanned = Error.Conflict("PRJ_MILESTONE_NOT_PLANNED", "Mốc không ở trạng thái chờ nghiệm thu.");

    public static readonly Error MilestoneNotSubmitted = Error.Conflict("PRJ_MILESTONE_NOT_SUBMITTED", "Mốc chưa trình nghiệm thu.");

    public static readonly Error CloseTasksOpen = Error.BusinessRule("PRJ_CLOSE_TASKS_OPEN",
        "Chưa đóng được dự án: còn công việc chưa hoàn thành hoặc chưa hủy (AC10, chốt 2026-12-12).");

    public static readonly Error CloseActionsOpen = Error.BusinessRule("PRJ_CLOSE_ACTIONS_OPEN",
        "Chưa đóng được dự án: còn hành động khắc phục gắn công việc của dự án chưa đóng hoặc chưa hủy (AC10, chốt 2026-12-12).");

    public static readonly Error CloseConditionsNotMet = Error.BusinessRule("PRJ_CLOSE_CONDITIONS_NOT_MET",
        "Chưa đủ điều kiện đóng: mọi mốc phải đã nghiệm thu (hoặc đã bỏ theo kế hoạch duyệt), không còn phiên bản kế hoạch hay timesheet chờ duyệt "
        + "(FR-PRJ-007 – hoàn thành công việc không tự đóng dự án).");

    public static readonly Error TimesheetNotDraft = Error.Conflict("PRJ_TIMESHEET_NOT_DRAFT", "Timesheet đã trình/duyệt/hủy: không sửa.");

    public static readonly Error TimesheetNotSubmitted = Error.Conflict("PRJ_TIMESHEET_NOT_SUBMITTED", "Timesheet chưa trình.");

    public static readonly Error MinutesInvalid = Error.Validation("minutes", "Số phút từ 1 đến 1.440.");

    public static readonly Error DayMinutesExceeded = Error.BusinessRule("PRJ_DAY_MINUTES_EXCEEDED",
        "Tổng thời gian ghi trong ngày của nhân viên vượt 1.440 phút.");

    public static readonly Error WorkDateInFuture = Error.Validation("workDate", "Không ghi thời gian cho ngày chưa tới.");

    public static readonly Error TimesheetTaskClosed = Error.BusinessRule("PRJ_TIMESHEET_TASK_CLOSED",
        "Chỉ ghi thời gian cho công việc chưa đóng của dự án đang thực hiện (FR-PRJ-004).");

    public static readonly Error NoLinkedEmployee = Error.BusinessRule("PRJ_NO_LINKED_EMPLOYEE", "Tài khoản chưa gắn hồ sơ nhân viên: không ghi được timesheet.");

    public static readonly Error SelfApproval = Error.BusinessRule("PRJ_SELF_APPROVAL", "Không tự duyệt timesheet của chính mình.");

    public static readonly Error NotTimesheetApprover = Error.Forbidden("PRJ_NOT_TIMESHEET_APPROVER",
        "Chỉ người phụ trách công việc hoặc chủ dự án duyệt timesheet (chốt 2026-11-12).");

    public static readonly Error NotTaskCollaborator = Error.Forbidden("PRJ_NOT_TASK_COLLABORATOR",
        "Người phối hợp chỉ cập nhật công việc mình phụ trách và công việc con (FR-PRJ-003, UAT-095).");

    public static readonly Error RateNotPositive = Error.Validation("hourlyRate", "Đơn giá phải dương.");

    public static readonly Error RatePeriodInvalid = Error.Validation("lastDay", "Ngày kết thúc hiệu lực không hợp lệ.");

    public static readonly Error RateOverlap = Error.Conflict("PRJ_RATE_OVERLAP",
        "Chức danh đã có đơn giá còn hiệu lực trùng khoảng: kết thúc đơn giá cũ trước khi thêm đơn giá mới.");

    public static readonly Error UserNotActive = Error.Validation("ownerUserId", "Người phụ trách phải là tài khoản đang hoạt động.");
}
