using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Credentials;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Training.Application.Commitments;
using Ems.Modules.Training.Application.Courses;
using Ems.Modules.Training.Contracts;
using Ems.Modules.Training.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Training;

/// <summary>
/// FR-TRN-006, UAT-092 (chốt 2026-11-13): cam kết theo ghi danh đã duyệt, số tiền gợi ý không tự áp, nghỉ việc trước hạn → khoản hoàn trả theo tỷ lệ
/// thời gian còn lại, duyệt SYS mới thành phải thu, ghi nhận thu cần chứng từ. Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.
/// </summary>
public sealed class CommitmentTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _approver, _first, _second, _third;
    private int _documents;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    /// <summary>If-Match hiện tại (B6).</summary>
    private Task<byte[]> EnrollmentVersion(Guid id) => _app.Trn(db => db.TrainingEnrollments.Where(e => e.Id == id).Select(e => e.RowVersion).SingleAsync());

    private Task<byte[]> CourseVersion(Guid id) => _app.Trn(db => db.TrainingCourses.Where(c => c.Id == id).Select(c => c.RowVersion).SingleAsync());

    private static readonly DateOnly Today = new(2026, 11, 10);

    private async Task SeedAsync()
    {
        _first = (await _app.Send(new CreateEmployeeCommand("NV01", "Học viên 1", null, null, null, null, null))).Value.Id;
        _second = (await _app.Send(new CreateEmployeeCommand("NV02", "Học viên 2", null, null, null, null, null))).Value.Id;
        _third = (await _app.Send(new CreateEmployeeCommand("NV03", "Học viên 3", null, null, null, null, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-trn", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        foreach (var type in new[] { "Training_Course", "Training_Repayment", "Employee_Decision" })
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

    private async Task<Guid> DocumentAsync() =>
        (await _app.Send(new CreateDocumentCommand($"CK-{++_documents}", "Văn bản cam kết", "Hop_Dong", "Noi_Bo"))).Value.Id;

    private Task<int> RunLifecycle() => _app.WithScope(sp => sp.GetRequiredService<CommitmentLifecycleService>().RunAsync(CancellationToken.None));

    /// <summary>Khóa học đã kết thúc: NV01, NV02 tham gia; NV03 rút tên trước khi duyệt; thực chi 9.000.000 VND.</summary>
    private async Task<Dictionary<Guid, Guid>> CompletedCourseAsync()
    {
        var bls = (await _app.Send(new CreateCredentialTypeCommand("BLS", "Hồi sinh tim phổi", true))).Value;
        var course = (await _app.Send(new CreateTrainingCourseCommand("BLS-CK", "Lớp BLS", _app.Clock.Now, _app.Clock.Now.AddHours(8), 10_000_000m, "VND", null,
            null, bls.Id))).Value;
        var enrollments = new Dictionary<Guid, Guid>();
        foreach (var employee in new[] { _first, _second, _third })
            enrollments[employee] = (await _app.Send(new EnrollCommand(course.Course.Id, employee))).Value.Enrollment.Id;
        await _app.Send(new WithdrawEnrollmentCommand(enrollments[_third], await EnrollmentVersion(enrollments[_third]), "Trực khoa"));
        var submitted = (await _app.Send(new SubmitTrainingCourseCommand(course.Course.Id, await CourseVersion(course.Course.Id)))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        course = (await _app.Send(new GetTrainingCourseQuery(course.Course.Id))).Value;
        course = (await _app.Send(new StartTrainingCourseCommand(course.Course.Id, V(course.RowVersion)))).Value;
        foreach (var e in course.Enrollments.Where(e => e.State == "Approved"))
            Assert.True((await _app.Send(new RecordEnrollmentResultCommand(e.Enrollment.Id, V(e.RowVersion), "Attended", "Completed", null, null))).IsSuccess);
        course = (await _app.Send(new GetTrainingCourseQuery(course.Course.Id))).Value;
        Assert.True((await _app.Send(new CompleteTrainingCourseCommand(course.Course.Id, V(course.RowVersion), 9_000_000m))).IsSuccess);
        return enrollments;
    }

    [Fact]
    public async Task UAT092_commitment_needs_approved_enrollment_and_signed_document_and_suggestion_is_not_applied()
    {
        await SeedAsync();
        var enrollments = await CompletedCourseAsync();

        var suggestion = (await _app.Send(new GetTrainingCommitmentSuggestionQuery(enrollments[_first]))).Value;
        Assert.Equal((9_000_000m, "VND", 2, 4_500_000m, Today), (suggestion.ActualCost, suggestion.CurrencyCode, suggestion.Attendees,
            suggestion.SuggestedAmount, suggestion.SuggestedStartDate));

        Assert.Equal("TRN_COMMITMENT_ENROLLMENT_NOT_APPROVED", (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_third], 24, 4_500_000m, "VND",
            Today, null))).Error.Code);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_first], 0, 4_500_000m, "VND", Today, null))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_first], 24, 0m, "VND", Today, null))).Error.Type);
        Assert.Equal("DOCUMENT_REFERENCE_NOT_FOUND", (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_first], 24, 1m, "VND", Today,
            Guid.NewGuid()))).Error.Code); // văn bản không tồn tại

        // Nhân sự nhập số tiền khác gợi ý: hệ thống giữ đúng số đã nhập.
        var draft = (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_first], 24, 5_000_000m, "vnd", Today, null))).Value;
        Assert.Equal((5_000_000m, "VND", new DateOnly(2028, 11, 10), "Draft", "NV01", "Học viên 1", "BLS-CK"), (draft.Commitment.Amount,
            draft.Commitment.CurrencyCode, draft.Commitment.EndDate, draft.Commitment.Status, draft.EmployeeCode, draft.EmployeeName, draft.CourseCode));
        Assert.Equal("TRN_COMMITMENT_EXISTS", (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_first], 24, 1m, "VND", Today, null))).Error.Code);
        Assert.Equal("TRN_COMMITMENT_DOCUMENT_REQUIRED", (await _app.Send(new ActivateTrainingCommitmentCommand(draft.Commitment.Id, V(draft.RowVersion))))
            .Error.Code);

        var signed = (await _app.Send(new UpdateTrainingCommitmentCommand(draft.Commitment.Id, V(draft.RowVersion), 24, 4_500_000m, "VND", Today,
            await DocumentAsync()))).Value;
        var active = (await _app.Send(new ActivateTrainingCommitmentCommand(signed.Commitment.Id, V(signed.RowVersion)))).Value;
        Assert.Equal("Active", active.Commitment.Status);
        Assert.Equal("TRN_COMMITMENT_LOCKED", (await _app.Send(new UpdateTrainingCommitmentCommand(active.Commitment.Id, V(active.RowVersion), 12, 1m, "VND",
            Today, null))).Error.Code);

        // Miễn có lý do.
        var other = (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_second], 12, 4_500_000m, "VND", Today, null))).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new WaiveTrainingCommitmentCommand(other.Commitment.Id, V(other.RowVersion), " "))).Error.Type);
        var waived = (await _app.Send(new WaiveTrainingCommitmentCommand(other.Commitment.Id, V(other.RowVersion), "Khóa bắt buộc theo vị trí"))).Value;
        Assert.Equal("Waived", waived.Commitment.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Training_Commitment" && a.Action == "Waive")));

        var list = (await _app.Send(new ListTrainingCommitmentsQuery(TrainingCommitmentStatus.Active, null, null))).Value;
        Assert.Equal(active.Commitment.Id, Assert.Single(list).Commitment.Id);

        _app.Permissions.AllowAll = false; // không được cấp quyền cam kết
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ListTrainingCommitmentsQuery(null, null, null))).Error.Type);
    }

    [Fact]
    public async Task UAT092_early_leave_drafts_prorated_repayment_which_becomes_receivable_only_after_approval()
    {
        await SeedAsync();
        var enrollments = await CompletedCourseAsync();
        async Task<TrainingCommitmentViewDto> ActiveAsync(Guid employee, int months)
        {
            var c = (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[employee], months, 4_500_000m, "VND", Today, await DocumentAsync()))).Value;
            return (await _app.Send(new ActivateTrainingCommitmentCommand(c.Commitment.Id, V(c.RowVersion)))).Value;
        }
        var leaver = await ActiveAsync(_first, 24);
        var stayer = await ActiveAsync(_second, 1);

        // NV01 có quyết định nghỉ việc đã duyệt, hiệu lực 10/12/2026.
        var decision = (await _app.Send(new CreateDecisionCommand(_first, "Nghi_Viec", "QD-NV01", Today.AddDays(30), null))).Value;
        var submittedDecision = (await _app.Send(new SubmitDecisionCommand(decision.Decision.Id))).Value;
        await Decide(submittedDecision.Id, WorkflowTaskDecision.Approved);

        Assert.Equal(0, await RunLifecycle()); // chưa tới ngày nghỉ, chưa hết hạn
        _app.Clock.Now = _app.Clock.Now.AddDays(31);
        Assert.Equal(2, await RunLifecycle());
        Assert.Equal(0, await RunLifecycle()); // chạy lại không lặp

        var fulfilled = (await _app.Send(new GetTrainingCommitmentQuery(stayer.Commitment.Id))).Value;
        Assert.Equal(("Fulfilled", null), (fulfilled.Commitment.Status, fulfilled.Repayment));
        var breached = (await _app.Send(new GetTrainingCommitmentQuery(leaver.Commitment.Id))).Value;
        Assert.Equal("Breached", breached.Commitment.Status);
        var repayment = breached.Repayment!;
        // 4.500.000 × 701 ngày còn lại (10/12/2026 → 10/11/2028) ÷ 731 ngày cam kết.
        Assert.Equal((new DateOnly(2026, 12, 10), 4_315_321.48m, 4_315_321.48m, "Draft"), (repayment.BasisDate, repayment.CalculatedAmount, repayment.Amount,
            repayment.Status));

        Assert.Equal(ErrorType.Validation, (await _app.Send(new AdjustTrainingRepaymentCommand(repayment.Id, V(repayment.RowVersion), 4_000_000m, null))).Error.Type);
        repayment = (await _app.Send(new AdjustTrainingRepaymentCommand(repayment.Id, V(repayment.RowVersion), 4_000_000m, "Trừ ngày phép chưa nghỉ"))).Value;
        Assert.Equal((4_315_321.48m, 4_000_000m), (repayment.CalculatedAmount, repayment.Amount));
        Assert.Equal("TRN_REPAYMENT_LOCKED", (await _app.Send(new CollectTrainingRepaymentCommand(repayment.Id, V(repayment.RowVersion), Today.AddDays(31),
            await DocumentAsync()))).Error.Code); // chưa duyệt → chưa phải thu

        var submitted = (await _app.Send(new SubmitTrainingRepaymentCommand(repayment.Id))).Value;
        Assert.Equal("TRN_REPAYMENT_LOCKED", (await _app.Send(new SubmitTrainingRepaymentCommand(repayment.Id))).Error.Code);
        await Decide(submitted.Id, WorkflowTaskDecision.Rejected);
        Assert.Equal("Draft", (await _app.Send(new GetTrainingCommitmentQuery(leaver.Commitment.Id))).Value.Repayment!.Status);
        submitted = (await _app.Send(new SubmitTrainingRepaymentCommand(repayment.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        repayment = (await _app.Send(new GetTrainingCommitmentQuery(leaver.Commitment.Id))).Value.Repayment!;
        Assert.Equal("Approved", repayment.Status);

        var today = Today.AddDays(31);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CollectTrainingRepaymentCommand(repayment.Id, V(repayment.RowVersion), today.AddDays(1),
            await DocumentAsync()))).Error.Type);
        var collected = (await _app.Send(new CollectTrainingRepaymentCommand(repayment.Id, V(repayment.RowVersion), today, await DocumentAsync()))).Value;
        Assert.Equal(("Collected", today), (collected.Status, collected.CollectedOn));
    }

    [Fact]
    public async Task UAT092_waiving_draft_repayment_waives_breached_commitment()
    {
        await SeedAsync();
        var enrollments = await CompletedCourseAsync();
        var c = (await _app.Send(new CreateTrainingCommitmentCommand(enrollments[_first], 12, 3_650_000m, "VND", Today, await DocumentAsync()))).Value;
        await _app.Send(new ActivateTrainingCommitmentCommand(c.Commitment.Id, V(c.RowVersion)));
        var decision = (await _app.Send(new CreateDecisionCommand(_first, "Nghi_Viec", "QD-NV01", Today, null))).Value;
        await Decide((await _app.Send(new SubmitDecisionCommand(decision.Decision.Id))).Value.Id, WorkflowTaskDecision.Approved);
        Assert.Equal(1, await RunLifecycle());

        var breached = (await _app.Send(new GetTrainingCommitmentQuery(c.Commitment.Id))).Value;
        Assert.Equal(3_650_000m, breached.Repayment!.Amount); // nghỉ ngay ngày bắt đầu nghĩa vụ → toàn bộ
        var cancelled = (await _app.Send(new CancelTrainingRepaymentCommand(breached.Repayment.Id, V(breached.Repayment.RowVersion), "Hoàn cảnh khó khăn"))).Value;
        Assert.Equal(("Cancelled", "Hoàn cảnh khó khăn"), (cancelled.Status, cancelled.Note));
        Assert.Equal("Waived", (await _app.Send(new GetTrainingCommitmentQuery(c.Commitment.Id))).Value.Commitment.Status);
    }

    [Theory]
    [InlineData("2026-10-01", 1200)] // nghỉ trước ngày bắt đầu nghĩa vụ → toàn bộ
    [InlineData("2026-11-10", 1200)]
    [InlineData("2027-05-10", 604.93)] // 184 / 365 ngày còn lại
    [InlineData("2027-11-10", 0)] // từ ngày kết thúc → 0
    [InlineData("2028-01-01", 0)]
    public void Repayment_is_prorated_by_remaining_days(string leave, decimal expected)
    {
        var commitment = TrainingCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), 12, 1200m, "VND", new DateOnly(2026, 11, 10), null);
        Assert.Equal(expected, commitment.RepaymentOn(DateOnly.Parse(leave, System.Globalization.CultureInfo.InvariantCulture)));
    }

    public void Dispose() => _app.Dispose();
}
