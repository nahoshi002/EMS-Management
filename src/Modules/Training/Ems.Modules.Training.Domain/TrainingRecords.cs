using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Training.Domain;

/// <summary>
/// Khóa học (FR-TRN-002/003, AC06, SQ09 – chốt 2026-11-12).
/// <code>
/// Draft ─trình SYS (kèm danh sách)→ Pending_Approval ─duyệt→ Approved ─bắt đầu→ In_Progress ─kết thúc→ Completed
/// Pending_Approval ─từ chối/trả→ Draft ; Approved ─tăng dự toán vượt ngưỡng→ Draft (trình lại) ; Draft/Approved ─hủy (lý do)→ Cancelled
/// </code>
/// </summary>
public sealed partial class TrainingCourse
{
    private static readonly StateMachine<TrainingCourseStatus> Transitions = new StateMachine<TrainingCourseStatus>("TRN_COURSE")
        .Allow(TrainingCourseStatus.Draft, TrainingCourseStatus.Pending_Approval, TrainingCourseStatus.Cancelled)
        .Allow(TrainingCourseStatus.Pending_Approval, TrainingCourseStatus.Approved, TrainingCourseStatus.Draft)
        .Allow(TrainingCourseStatus.Approved, TrainingCourseStatus.In_Progress, TrainingCourseStatus.Draft, TrainingCourseStatus.Cancelled)
        .Allow(TrainingCourseStatus.In_Progress, TrainingCourseStatus.Completed);

    public static TrainingCourse Create(Guid companyId, string code, string name, DateTimeOffset startAt, DateTimeOffset endAt, decimal? budget)
    {
        var course = new TrainingCourse
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            Status = TrainingCourseStatus.Draft,
        };
        course.Set(name, startAt, endAt, budget);
        return course;
    }

    public bool IsEditable => Status is TrainingCourseStatus.Draft or TrainingCourseStatus.Approved;

    /// <summary>Đã duyệt danh sách và chưa kết thúc: ghi danh mới phải duyệt riêng.</summary>
    public bool IsRunning => Status is TrainingCourseStatus.Approved or TrainingCourseStatus.In_Progress;

    public bool IsOpen => Status is not (TrainingCourseStatus.Completed or TrainingCourseStatus.Cancelled);

    public bool AcceptsResults => Status is TrainingCourseStatus.In_Progress or TrainingCourseStatus.Completed;

    public void Set(string name, DateTimeOffset startAt, DateTimeOffset endAt, decimal? budget)
    {
        Guard.Against(!IsEditable, TrainingErrors.CourseLocked);
        Guard.Against(endAt <= startAt, TrainingErrors.ScheduleInvalid);
        Guard.Against(budget is < 0, TrainingErrors.AmountInvalid);
        Name = Guard.Required(name, "name", 200);
        StartAt = startAt;
        EndAt = endAt;
        BudgetAmount = budget;
    }

    public bool Overlaps(DateTimeOffset start, DateTimeOffset end) => StartAt < end && start < EndAt;

    public void Submit() => Status = Transitions.Move(Status, TrainingCourseStatus.Pending_Approval);

    public void Approve() => Status = Transitions.Move(Status, TrainingCourseStatus.Approved);

    public void ReturnToDraft() => Status = Transitions.Move(Status, TrainingCourseStatus.Draft);

    public void Start() => Status = Transitions.Move(Status, TrainingCourseStatus.In_Progress);

    public void Complete() => Status = Transitions.Move(Status, TrainingCourseStatus.Completed);

    public void Cancel() => Status = Transitions.Move(Status, TrainingCourseStatus.Cancelled);
}

/// <summary>Chi tiết khóa học (bảng mở rộng 1–1): giảng viên, địa điểm, tiền tệ, chi phí thực tế, chứng chỉ cấp. Không liên thông FIN.</summary>
public sealed partial class TrainingCourseDetail
{
    public static TrainingCourseDetail Create(Guid companyId, Guid courseId) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), TrainingCourseId = Guard.Required(courseId, "courseId") };

    public void Set(string? instructor, string? location, string? currencyCode, Guid? credentialTypeId, decimal? budget)
    {
        var currency = NormalizeCurrency(currencyCode);
        Guard.Against(budget is not null && currency is null, TrainingErrors.CurrencyRequired);
        Instructor = Guard.Optional(instructor, "instructor", 300);
        Location = Guard.Optional(location, "location", 300);
        CurrencyCode = currency;
        CredentialTypeId = credentialTypeId;
    }

    public void SetActualCost(decimal? cost)
    {
        Guard.Against(cost is < 0, TrainingErrors.AmountInvalid);
        Guard.Against(cost is not null && CurrencyCode is null, TrainingErrors.CurrencyRequired);
        ActualCost = cost;
    }

    private static string? NormalizeCurrency(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var value = code.Trim().ToUpperInvariant();
        Guard.Against(value.Length != 3 || !value.All(char.IsAsciiLetterUpper), TrainingErrors.CurrencyRequired);
        return value;
    }
}

/// <summary>
/// Ghi danh và kết quả (FR-TRN-003/004, BR-CER-01 – chốt 2026-11-12): tham gia (Attended/Partial/Absent) → hoàn thành (Completed/Not_Completed, cần đã
/// tham gia) → đánh giá (Passed/Failed, cần đã hoàn thành). Ba kết quả khác nhau; không kết quả nào tự tạo chứng chỉ hợp lệ.
/// </summary>
public sealed partial class TrainingEnrollment
{
    public static readonly string[] AttendanceValues = ["Attended", "Partial", "Absent"];
    public static readonly string[] CompletionValues = ["Completed", "Not_Completed"];
    public static readonly string[] AssessmentValues = ["Passed", "Failed"];

    public static TrainingEnrollment Create(Guid companyId, Guid courseId, Guid employeeId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            TrainingCourseId = Guard.Required(courseId, "courseId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
        };

    /// <summary>Đánh giá đạt (Assessment_Result bắt đầu bằng "Passed").</summary>
    public bool Passed => AssessmentResult is { } a && (a == "Passed" || a.StartsWith("Passed:", StringComparison.Ordinal));

    public void RecordResult(string? attendance, string? completion, string? assessment, string? note)
    {
        Guard.Against(attendance is not null && !AttendanceValues.Contains(attendance), TrainingErrors.ResultInvalid("attendance"));
        Guard.Against(completion is not null && !CompletionValues.Contains(completion), TrainingErrors.ResultInvalid("completion"));
        Guard.Against(assessment is not null && !AssessmentValues.Contains(assessment), TrainingErrors.ResultInvalid("assessment"));
        var newAttendance = attendance ?? AttendanceResult;
        var newCompletion = completion ?? CompletionResult;
        // BR-CER-01, FR-TRN-004: hoàn thành cần đã tham gia; đánh giá đạt/không đạt cần đã hoàn thành.
        Guard.Against(newCompletion == "Completed" && newAttendance is not ("Attended" or "Partial"), TrainingErrors.CompletionNeedsAttendance);
        Guard.Against(assessment is not null && newCompletion != "Completed", TrainingErrors.AssessmentNeedsCompletion);
        Guard.Against(EmployeeCredentialId is not null, TrainingErrors.CredentialRecorded);
        AttendanceResult = newAttendance;
        CompletionResult = newCompletion;
        if (assessment is not null)
        {
            var text = string.IsNullOrWhiteSpace(note) ? assessment : $"{assessment}: {note.Trim()}";
            AssessmentResult = Guard.Required(text, "assessment", 100);
        }
        else if (newCompletion != "Completed") AssessmentResult = null;
    }

    /// <summary>
    /// FR-TRN-005, SQ09. C16 (chốt 2026-12-12): hồ sơ CER trước đó bị từ chối xác minh thì ghi nhận lại từ chính ghi danh này
    /// (<paramref name="previousRejected"/>); hồ sơ cũ giữ nguyên ở CER làm lịch sử.
    /// </summary>
    public void LinkCredential(Guid credentialId, bool previousRejected = false)
    {
        Guard.Against(!Passed, TrainingErrors.NotPassed);
        Guard.Against(EmployeeCredentialId is not null && !previousRejected, TrainingErrors.CredentialRecorded);
        EmployeeCredentialId = credentialId;
    }
}

/// <summary>Trạng thái duyệt cử đi học (bảng mở rộng 1–1): Pending → Approved; rút tên = Withdrawn (không xóa).</summary>
public sealed partial class TrainingEnrollmentState
{
    public static TrainingEnrollmentState Create(Guid companyId, Guid enrollmentId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            TrainingEnrollmentId = Guard.Required(enrollmentId, "enrollmentId"),
            Status = TrainingEnrollmentStateStatus.Pending,
        };

    public bool IsActive => Status != TrainingEnrollmentStateStatus.Withdrawn;

    public void Approve(DateTimeOffset at)
    {
        Guard.Against(Status != TrainingEnrollmentStateStatus.Pending, TrainingErrors.EnrollmentNotPending);
        Status = TrainingEnrollmentStateStatus.Approved;
        ApprovedAt = at;
    }

    public void Withdraw(string reason)
    {
        Guard.Against(!IsActive, TrainingErrors.EnrollmentWithdrawn);
        Status = TrainingEnrollmentStateStatus.Withdrawn;
        Reason = Guard.Required(reason, "reason", 1000);
    }
}

/// <summary>Đề nghị đào tạo (bảng mở rộng, FR-TRN-001): mục tiêu, đúng một đối tượng (nhân viên hoặc vị trí), lý do.</summary>
public sealed partial class TrainingNeed
{
    public static TrainingNeed Create(Guid companyId, Guid? employeeId, Guid? positionId, Guid? credentialTypeId, string objective, string reason)
    {
        Guard.Against(employeeId is null == positionId is null, TrainingErrors.NeedTargetRequired);
        return new TrainingNeed
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = employeeId,
            PositionId = positionId,
            CredentialTypeId = credentialTypeId,
            Objective = Guard.Required(objective, "objective", 1000),
            Reason = Guard.Required(reason, "reason", 1000),
            Status = TrainingNeedStatus.Open,
        };
    }

    public void Plan(Guid courseId)
    {
        Guard.Against(Status is not (TrainingNeedStatus.Open or TrainingNeedStatus.Planned), TrainingErrors.NeedClosed);
        TrainingCourseId = courseId;
        Status = TrainingNeedStatus.Planned;
    }

    public void Close(bool rejected)
    {
        Guard.Against(Status is TrainingNeedStatus.Closed or TrainingNeedStatus.Rejected, TrainingErrors.NeedClosed);
        Status = rejected ? TrainingNeedStatus.Rejected : TrainingNeedStatus.Closed;
    }
}

public static class TrainingErrors
{
    public static readonly Error CourseLocked = Error.Conflict("TRN_COURSE_LOCKED", "Khóa học đang chờ duyệt, đang diễn ra hoặc đã kết thúc: không sửa kế hoạch.");

    public static readonly Error ScheduleInvalid = Error.Validation("endAt", "Thời điểm kết thúc phải sau thời điểm bắt đầu.");

    public static readonly Error AmountInvalid = Error.Validation("amount", "Số tiền không âm.");

    public static readonly Error CurrencyRequired = Error.Validation("currencyCode", "Dự toán/chi phí phải kèm mã tiền tệ 3 chữ cái.");

    public static Error ResultInvalid(string field) => Error.Validation(field, "Giá trị kết quả không thuộc danh mục (FR-TRN-004).");

    public static readonly Error CompletionNeedsAttendance = Error.Validation("completion",
        "Chỉ ghi hoàn thành khi học viên đã tham gia (BR-CER-01: tham gia ≠ hoàn thành).");

    public static readonly Error AssessmentNeedsCompletion = Error.Validation("assessment",
        "Chỉ đánh giá đạt/không đạt khi học viên đã hoàn thành (BR-CER-01).");

    public static readonly Error NotPassed = Error.BusinessRule("TRN_NOT_PASSED", "Chỉ ghi nhận chứng chỉ cho học viên đạt yêu cầu (FR-TRN-005).");

    public static readonly Error CredentialRecorded = Error.Conflict("TRN_CREDENTIAL_RECORDED", "Đã ghi nhận chứng chỉ cho ghi danh này: kết quả không đổi.");

    public static readonly Error CourseNoCredential = Error.BusinessRule("TRN_COURSE_NO_CREDENTIAL", "Khóa học không cấp loại chứng chỉ nào.");

    public static readonly Error EnrollmentDuplicate = Error.Conflict("TRN_ENROLLMENT_DUPLICATE", "Nhân viên đã ghi danh khóa học này (FR-TRN-003).");

    public static readonly Error EnrollmentNotPending = Error.Conflict("TRN_ENROLLMENT_NOT_PENDING", "Ghi danh không ở trạng thái chờ duyệt.");

    public static readonly Error EnrollmentWithdrawn = Error.Conflict("TRN_ENROLLMENT_WITHDRAWN", "Ghi danh đã rút tên.");

    public static readonly Error EnrollmentNotApproved = Error.Conflict("TRN_ENROLLMENT_NOT_APPROVED", "Ghi danh chưa được duyệt cử đi học.");

    public static readonly Error CourseNotRunning = Error.Conflict("TRN_COURSE_NOT_RUNNING", "Khóa học chưa diễn ra hoặc đã kết thúc.");

    public static readonly Error EnrollmentClosed = Error.Conflict("TRN_ENROLLMENT_CLOSED", "Khóa học đã kết thúc hoặc đã hủy: không ghi danh.");

    public static readonly Error NeedTargetRequired = Error.Validation("target", "Đề nghị có đúng một đối tượng: nhân viên hoặc vị trí (FR-TRN-001).");

    public static readonly Error NeedClosed = Error.Conflict("TRN_NEED_CLOSED", "Đề nghị đã đóng.");

    public static readonly Error ReasonRequired = Error.Validation("reason", "Ghi lý do.");
}
