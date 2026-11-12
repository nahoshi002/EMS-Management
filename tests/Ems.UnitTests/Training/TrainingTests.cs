using Ems.Modules.HumanResource.Application.Credentials;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Training.Application;
using Ems.Modules.Training.Application.Courses;
using Ems.Modules.Training.Contracts;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.Training;

/// <summary>TRN FR-TRN-001..006, UAT-087..092, BR-CER-01, SQ09, AC06 qua pipeline thật và quy trình SYS thật. Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.</summary>
public sealed class TrainingTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _approver, _position, _first, _second;
    private CredentialTypeDto _bls = null!;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private DateTimeOffset At(int days, int hours = 0) => _app.Clock.Now.AddDays(days).AddHours(hours);

    private async Task SeedAsync()
    {
        var unit = (await _app.Send(new CreateDepartmentCommand("KCC", "Khoa Cấp cứu", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        _position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _first = (await _app.Send(new CreateEmployeeCommand("NV01", "Học viên 1", null, null, null, null, null))).Value.Id;
        _second = (await _app.Send(new CreateEmployeeCommand("NV02", "Học viên 2", null, null, null, null, null))).Value.Id;
        _bls = (await _app.Send(new CreateCredentialTypeCommand("BLS", "Hồi sinh tim phổi", true))).Value;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-trn", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        foreach (var type in new[] { "Training_Course", "Training_Enrollment" })
        {
            var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand($"QT-{type}", $"Duyệt {type}",
                type))).Value;
            var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
            var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
                _app.Clock.Now.AddDays(-1)))).Value;
            await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        }
    }

    private async Task Decide(Guid instanceId, WorkflowTaskDecision decision)
    {
        var me = _app.User.UserId;
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instanceId && t.Status == WorkflowTaskStatus.Pending));
        _app.User.UserId = _approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id, decision,
            decision == WorkflowTaskDecision.Approved ? null : "Bổ sung"))).IsSuccess);
        _app.User.UserId = me;
        await _app.RunWorkflowOutboxAsync();
    }

    private async Task<TrainingCourseViewDto> CourseAsync(string code, int startDay = 5, decimal? budget = 10_000_000m) =>
        (await _app.Send(new CreateTrainingCourseCommand(code, $"Lớp {code}", At(startDay), At(startDay, 8), budget, budget is null ? null : "VND", "BS. Lê",
            "Hội trường A", _bls.Id))).Value;

    private async Task<TrainingCourseViewDto> GetAsync(Guid id) => (await _app.Send(new GetTrainingCourseQuery(id))).Value;

    private async Task<TrainingCourseViewDto> ApprovedAsync(TrainingCourseViewDto course)
    {
        var submitted = await _app.Send(new SubmitTrainingCourseCommand(course.Course.Id));
        Assert.True(submitted.IsSuccess, submitted.IsFailure ? submitted.Error.Code : null);
        await Decide(submitted.Value.Id, WorkflowTaskDecision.Approved);
        return await GetAsync(course.Course.Id);
    }

    // ---- FR-TRN-001 nhu cầu (UAT-087, case 21) ----

    [Fact]
    public async Task UAT087_need_has_objective_target_reason_and_links_course()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTrainingNeedCommand(null, null, _bls.Id, "Đạt BLS", "Thiếu chứng chỉ"))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTrainingNeedCommand(_first, _position, null, "Đạt BLS", "x"))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTrainingNeedCommand(null, _position, null, " ", "x"))).Error.Type);
        var need = (await _app.Send(new CreateTrainingNeedCommand(null, _position, _bls.Id, "Mọi điều dưỡng có BLS", "Yêu cầu vị trí mới"))).Value;
        var course = await CourseAsync("BLS-01");
        var planned = (await _app.Send(new PlanTrainingNeedCommand(need.Id, V(need.RowVersion), course.Course.Id))).Value;
        Assert.Equal(("Planned", course.Course.Id), (planned.Status, planned.TrainingCourseId));
        Assert.Single((await GetAsync(course.Course.Id)).Needs);
    }

    // ---- FR-TRN-002/003 kế hoạch, duyệt, ghi danh (UAT-088/089, cases 22–25) ----

    [Fact]
    public async Task UAT088_UAT089_course_and_roster_approved_together_late_enrollment_separately_and_budget_reapproval()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTrainingCourseCommand("X", "x", At(5), At(4), null, null, null, null, null))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTrainingCourseCommand("X", "x", At(5), At(6), 100m, null, null, null, null))).Error.Type);
        var course = await CourseAsync("BLS-02");
        var first = (await _app.Send(new EnrollCommand(course.Course.Id, _first))).Value;
        Assert.Equal("TRN_ENROLLMENT_DUPLICATE", (await _app.Send(new EnrollCommand(course.Course.Id, _first))).Error.Code);
        // Trùng giờ với khóa khác: vẫn ghi danh, kèm cảnh báo.
        var other = await CourseAsync("ACLS-02");
        var warned = (await _app.Send(new EnrollCommand(other.Course.Id, _first))).Value;
        Assert.Contains(warned.Warnings, w => w.Contains("BLS-02"));

        course = await ApprovedAsync(course);
        Assert.Equal(("Approved", "Approved"), (course.Course.Status, course.Enrollments.Single(e => e.Enrollment.Id == first.Enrollment.Id).State));

        // Học viên thêm sau khi duyệt: chờ duyệt riêng.
        var late = (await _app.Send(new EnrollCommand(course.Course.Id, _second))).Value;
        Assert.Equal("Pending", late.State);
        var lateSubmitted = (await _app.Send(new SubmitEnrollmentCommand(late.Enrollment.Id))).Value;
        await Decide(lateSubmitted.Id, WorkflowTaskDecision.Approved);
        Assert.Equal("Approved", (await GetAsync(course.Course.Id)).Enrollments.Single(e => e.Enrollment.Id == late.Enrollment.Id).State);

        // Tăng dự toán: dưới ngưỡng giữ Approved, vượt ngưỡng về Draft.
        var settings = await _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<IOptions<TrainingOptions>>().Value));
        settings.BudgetReapprovalPercent = 10;
        course = await GetAsync(course.Course.Id);
        var small = (await _app.Send(new UpdateTrainingCourseCommand(course.Course.Id, V(course.RowVersion), course.Course.Name, course.Course.StartAt,
            course.Course.EndAt, 10_500_000m, "VND", null, null, _bls.Id))).Value;
        Assert.Equal("Approved", small.Course.Status);
        var big = (await _app.Send(new UpdateTrainingCourseCommand(course.Course.Id, V(small.RowVersion), course.Course.Name, course.Course.StartAt,
            course.Course.EndAt, 13_000_000m, "VND", null, null, _bls.Id))).Value;
        Assert.Equal("Draft", big.Course.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Training_Course" && a.Action == "Budget_Reapproval")));

        // Rút tên thay cho xóa.
        var withdrawn = (await _app.Send(new WithdrawEnrollmentCommand(late.Enrollment.Id, "Trực cấp cứu"))).Value;
        Assert.Equal(("Withdrawn", "Trực cấp cứu"), (withdrawn.State, withdrawn.WithdrawReason));
    }

    // ---- FR-TRN-004/005 kết quả, chứng chỉ (UAT-090/091, BR-CER-01, cases 26–27) ----

    [Fact]
    public async Task UAT090_UAT091_attendance_completion_pass_are_distinct_and_credential_waits_for_verification()
    {
        await SeedAsync();
        var course = await CourseAsync("BLS-03", startDay: 0);
        var enrollment = (await _app.Send(new EnrollCommand(course.Course.Id, _first))).Value;
        course = await ApprovedAsync(course);
        var id = enrollment.Enrollment.Id;
        var current = course.Enrollments.Single(e => e.Enrollment.Id == id);
        Assert.Equal("TRN_COURSE_NOT_RUNNING", (await _app.Send(new RecordEnrollmentResultCommand(id, V(current.RowVersion), "Attended", null, null, null))).Error.Code);
        course = (await _app.Send(new StartTrainingCourseCommand(course.Course.Id, V(course.RowVersion)))).Value;

        Assert.Equal(ErrorType.Validation, (await _app.Send(new RecordEnrollmentResultCommand(id, V(current.RowVersion), "Absent", "Completed", null, null)))
            .Error.Type); // vắng → không hoàn thành
        Assert.Equal(ErrorType.Validation, (await _app.Send(new RecordEnrollmentResultCommand(id, V(current.RowVersion), "Attended", null, "Passed", null)))
            .Error.Type); // chưa hoàn thành → không đánh giá đạt
        var attended = (await _app.Send(new RecordEnrollmentResultCommand(id, V(current.RowVersion), "Attended", null, null, null))).Value;
        Assert.Equal("TRN_NOT_PASSED", (await _app.Send(new RecordEnrollmentCredentialCommand(id, V(attended.RowVersion), "BLS-001", "Hội Tim mạch",
            new DateOnly(2026, 11, 10), new DateOnly(2028, 11, 9), false, null))).Error.Code);
        var passed = (await _app.Send(new RecordEnrollmentResultCommand(id, V(attended.RowVersion), null, "Completed", "Passed", "9/10"))).Value;
        Assert.Equal(("Attended", "Completed", "Passed: 9/10"), (passed.Enrollment.AttendanceResult, passed.Enrollment.CompletionResult,
            passed.Enrollment.AssessmentResult));

        var recorded = (await _app.Send(new RecordEnrollmentCredentialCommand(id, V(passed.RowVersion), "BLS-001", "Hội Tim mạch", new DateOnly(2026, 11, 10),
            new DateOnly(2028, 11, 9), false, null))).Value;
        var credentialId = recorded.Enrollment.EmployeeCredentialId!.Value;
        var credential = (await _app.Send(new GetCredentialQuery(credentialId))).Value;
        Assert.Equal(("Pending", _first), (credential.Credential.VerificationStatus, credential.Credential.EmployeeId)); // không tự Verified
        Assert.Equal("TRN_CREDENTIAL_RECORDED", (await _app.Send(new RecordEnrollmentCredentialCommand(id, V(recorded.RowVersion), "BLS-002", "x",
            new DateOnly(2026, 11, 10), new DateOnly(2028, 11, 9), false, null))).Error.Code);
    }

    // ---- FR-TRN-006, API-TRN-06 báo cáo (UAT-092, case 28) ----

    [Fact]
    public async Task UAT092_report_counts_results_separately_and_costs_by_currency()
    {
        await SeedAsync();
        var course = await CourseAsync("BLS-04", startDay: 0);
        var first = (await _app.Send(new EnrollCommand(course.Course.Id, _first))).Value;
        var second = (await _app.Send(new EnrollCommand(course.Course.Id, _second))).Value;
        course = await ApprovedAsync(course);
        course = (await _app.Send(new StartTrainingCourseCommand(course.Course.Id, V(course.RowVersion)))).Value;
        var a = course.Enrollments.Single(e => e.Enrollment.Id == first.Enrollment.Id);
        var b = course.Enrollments.Single(e => e.Enrollment.Id == second.Enrollment.Id);
        await _app.Send(new RecordEnrollmentResultCommand(a.Enrollment.Id, V(a.RowVersion), "Attended", "Completed", "Passed", null));
        await _app.Send(new RecordEnrollmentResultCommand(b.Enrollment.Id, V(b.RowVersion), "Partial", "Not_Completed", null, null));
        course = await GetAsync(course.Course.Id);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CompleteTrainingCourseCommand(course.Course.Id, V(course.RowVersion), -1m))).Error.Type);
        await _app.Send(new CompleteTrainingCourseCommand(course.Course.Id, V(course.RowVersion), 9_200_000m));
        await _app.Send(new CreateTrainingNeedCommand(_second, null, _bls.Id, "Hoàn thành BLS", "Chưa hoàn thành khóa"));

        var report = (await _app.Send(new GetTrainingReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)))).Value;
        Assert.Equal((2, 2, 1, 1, 0, 1), (report.Enrolled, report.Attended, report.Completed, report.Passed, report.CredentialsRecorded, report.OpenNeeds));
        Assert.Equal(new TrainingCostDto("VND", 10_000_000m, 9_200_000m), Assert.Single(report.Costs));
        Assert.Equal("Completed", Assert.Single(report.CoursesByStatus).Key);

        _app.Permissions.AllowAll = false; // không được cấp quyền TRN (vd ADMIN)
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetTrainingReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)))).Error.Type);
    }

    public void Dispose() => _app.Dispose();
}
