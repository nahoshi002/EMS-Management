using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// FR-HR-002 tiếp nhận và thử việc, UAT-017 (chốt 2026-11-13): đạt cần đánh giá + quyết định chính thức đã duyệt, đổi trạng thái tới ngày hiệu lực;
/// không đạt = quyết định nghỉ việc; gia hạn có lý do; checklist tiếp nhận; nhắc hạn chống trùng. Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.
/// </summary>
public sealed class ProbationTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _approver, _employee, _employeeUser, _mentor, _mentorEmployee;
    private int _numbers;

    private static readonly DateOnly Today = new(2026, 11, 10);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _author = _app.User.UserId;
        var unit = (await _app.Send(new CreateDepartmentCommand("KKB", "Khoa Khám bệnh", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn Văn A", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_employee, position, unit, true, Today, null));
        await _app.ApproveAsync("Employee", _employee);
        _employeeUser = (await _app.Send(new CreateUserCommand("nv01", "Employee", _employee, null))).Value.Id;
        _mentorEmployee = (await _app.Send(new CreateEmployeeCommand("NV02", "Trần Thị B", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_mentorEmployee, position, unit, true, Today, null));
        await _app.ApproveAsync("Employee", _mentorEmployee);
        _mentor = (await _app.Send(new CreateUserCommand("hd01", "Employee", _mentorEmployee, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-tv", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        foreach (var type in new[] { "Employee_Decision", "Employee_Evaluation" })
        {
            var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand($"QT-{type}", $"Duyệt {type}",
                type))).Value;
            var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
            var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
                _app.Clock.Now.AddDays(-1)))).Value;
            await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        }
    }

    private async Task Approve(Guid instanceId)
    {
        var me = _app.User.UserId;
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instanceId && t.Status == WorkflowTaskStatus.Pending));
        _app.User.UserId = _approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null)))
            .IsSuccess);
        _app.User.UserId = me;
        await _app.RunWorkflowOutboxAsync();
    }

    private async Task<Guid> DecisionAsync(string type, DateOnly effective, bool approve = true)
    {
        var decision = (await _app.Send(new CreateDecisionCommand(_employee, type, $"QD-{++_numbers}", effective, null))).Value;
        if (approve) await Approve((await _app.Send(new SubmitDecisionCommand(decision.Decision.Id))).Value.Id);
        return decision.Decision.Id;
    }

    private async Task<Guid> ApprovedEvaluationAsync()
    {
        var evaluation = (await _app.Send(new OpenEvaluationCommand(_employee, "Thu_Viec", _mentorEmployee))).Value;
        _app.User.UserId = _mentor;
        await _app.Send(new RecordEvaluationCommand(evaluation.Evaluation.Id, V(evaluation.RowVersion), "Nắm quy trình khoa", "Đạt yêu cầu"));
        var submitted = (await _app.Send(new SubmitEvaluationCommand(evaluation.Evaluation.Id))).Value;
        _app.User.UserId = _author;
        await Approve(submitted.Id);
        return evaluation.Evaluation.Id;
    }

    private Task<int> ApplyConclusions() =>
        _app.WithScope(sp => sp.GetRequiredService<ProbationService>().ApplyConclusionsAsync(CancellationToken.None));

    private Task<int> Remind() => _app.WithScope(sp => sp.GetRequiredService<ProbationService>().RemindAsync(CancellationToken.None));

    [Fact]
    public async Task UAT017_pass_needs_approved_evaluation_and_confirmation_decision_and_applies_on_effective_date()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new OpenProbationCommand(_employee, _employee, Today, Today.AddDays(60)))).Error.Type);
        var probation = (await _app.Send(new OpenProbationCommand(_employee, _mentorEmployee, Today, Today.AddDays(60)))).Value;
        Assert.Equal(("Ongoing", "NV01", 60), (probation.Probation.Status, probation.EmployeeCode, probation.DaysLeft));
        // Checklist từ mẫu; không ai giữ vai trò mẫu → người hướng dẫn phụ trách; hạn = ngày bắt đầu + số ngày.
        Assert.Equal([("Cap_Tai_Khoan", Today.AddDays(1)), ("Huong_Dan_Noi_Quy", Today.AddDays(7))],
            probation.Tasks.Select(t => (t.Type, t.DueDate!.Value)).Order());
        Assert.All(probation.Tasks, t => Assert.Equal(_mentor, t.OwnerUserId));
        // Chọn người theo nhân viên (chốt 2026-11-13): hiển thị "mã – tên"; nhân viên chưa có tài khoản → lỗi trường.
        Assert.Equal(("NV02 – Trần Thị B", _mentorEmployee), (probation.People[_mentor], probation.MentorEmployeeId));
        var noAccount = (await _app.Send(new CreateEmployeeCommand("NV03", "Lê Văn C", null, null, null, null, null))).Value.Id;
        Assert.Equal("mentorEmployeeId", (await _app.Send(new UpdateProbationCommand(probation.Probation.Id, V(probation.RowVersion), noAccount,
            probation.Probation.PlannedEndDate, null))).Error.FieldErrors!.Keys.Single());
        Assert.Equal("HR_PROBATION_ONGOING", (await _app.Send(new OpenProbationCommand(_employee, _mentorEmployee, Today, Today.AddDays(30)))).Error.Code);

        // UAT-017: quyết định chưa duyệt, sai loại, hoặc thiếu đánh giá → từ chối.
        var draft = await DecisionAsync("Chinh_Thuc", Today.AddDays(5), approve: false);
        Assert.Equal("HR_PROBATION_DECISION_INVALID", (await _app.Send(new ConcludeProbationCommand(probation.Probation.Id, V(probation.RowVersion), draft,
            null))).Error.Code);
        var reward = await DecisionAsync("Khen_Thuong", Today);
        Assert.Equal("HR_PROBATION_DECISION_INVALID", (await _app.Send(new ConcludeProbationCommand(probation.Probation.Id, V(probation.RowVersion), reward,
            null))).Error.Code);
        var confirmation = await DecisionAsync("Chinh_Thuc", Today.AddDays(5));
        Assert.Equal("HR_PROBATION_EVALUATION_REQUIRED", (await _app.Send(new ConcludeProbationCommand(probation.Probation.Id, V(probation.RowVersion),
            confirmation, null))).Error.Code);

        var evaluation = await ApprovedEvaluationAsync();
        var concluded = (await _app.Send(new ConcludeProbationCommand(probation.Probation.Id, V(probation.RowVersion), confirmation, evaluation))).Value;
        // Việc tiếp nhận còn mở chỉ cảnh báo; trạng thái chờ ngày hiệu lực.
        Assert.Equal(2, concluded.Warnings.Count);
        Assert.Equal(("Ongoing", "Passed", Today.AddDays(5)), (concluded.Probation.Probation.Status, concluded.Probation.Outcome, concluded.Probation.EffectiveDate));
        Assert.Equal("HR_PROBATION_LOCKED", (await _app.Send(new UpdateProbationCommand(probation.Probation.Id, V(concluded.RowVersion), _mentorEmployee,
            Today.AddDays(90), "Gia hạn"))).Error.Code);

        Assert.Equal(0, await ApplyConclusions());
        _app.Clock.Now = _app.Clock.Now.AddDays(5);
        Assert.Equal(1, await ApplyConclusions());
        Assert.Equal(0, await ApplyConclusions()); // chạy lại không lặp
        Assert.Equal("Passed", (await _app.Send(new GetProbationQuery(probation.Probation.Id))).Value.Probation.Status);
    }

    [Fact]
    public async Task Extension_needs_reason_reminders_dedupe_cancel_and_termination_fails_probation()
    {
        await SeedAsync();
        var probation = (await _app.Send(new OpenProbationCommand(_employee, _mentorEmployee, Today.AddDays(-50), Today.AddDays(7)))).Value;

        // Nhắc mốc 7 ngày cho người hướng dẫn; chạy lại không trùng; gia hạn (có lý do) thì nhắc theo ngày mới.
        Assert.Equal(1, await Remind());
        Assert.Equal(0, await Remind());
        Assert.Equal("reason", (await _app.Send(new UpdateProbationCommand(probation.Probation.Id, V(probation.RowVersion), _mentorEmployee, Today.AddDays(14),
            null))).Error.FieldErrors!.Keys.Single());
        var extended = (await _app.Send(new UpdateProbationCommand(probation.Probation.Id, V(probation.RowVersion), _mentorEmployee, Today.AddDays(14),
            "Cần thêm thời gian đánh giá kỹ năng"))).Value;
        Assert.Equal(14, extended.DaysLeft);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(l => l.ResourceType == "Employee_Probation" && l.Action == "Extend")));
        Assert.Equal(1, await Remind());
        Assert.Single((await _app.Send(new ListProbationsQuery(null, null, 15, false))).Value);
        _app.User.UserId = _mentor;
        Assert.Single((await _app.Send(new ListProbationsQuery(null, null, null, true))).Value); // tôi hướng dẫn

        // Checklist: người phụ trách xong cần bằng chứng; miễn cần lý do (nhân sự).
        var task = extended.Tasks[0];
        Assert.Equal("HR_EVIDENCE_REQUIRED", (await _app.Send(new CompleteOnboardingTaskCommand(task.Id, V(task.RowVersion), Guid.NewGuid()))).Error.Code);
        _app.User.UserId = _author;
        var evidence = (await _app.Send(new CreateDocumentCommand("VB-TV", "Biên bản", "Hop_Dong", "Noi_Bo"))).Value.Id;
        _app.User.UserId = _mentor;
        Assert.Equal("Done", (await _app.Send(new CompleteOnboardingTaskCommand(task.Id, V(task.RowVersion), evidence))).Value.Status);
        _app.User.UserId = _author;
        var other = extended.Tasks[1];
        Assert.Equal(ErrorType.Validation, (await _app.Send(new WaiveOnboardingTaskCommand(other.Id, V(other.RowVersion), " "))).Error.Type);
        Assert.Equal("Waived", (await _app.Send(new WaiveOnboardingTaskCommand(other.Id, V(other.RowVersion), "Đã có tài khoản"))).Value.Status);

        // Hủy cần lý do; sau khi hủy được mở đợt mới.
        var current = (await _app.Send(new GetProbationQuery(probation.Probation.Id))).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CancelProbationCommand(probation.Probation.Id, V(current.RowVersion), " "))).Error.Type);
        Assert.Equal("Cancelled", (await _app.Send(new CancelProbationCommand(probation.Probation.Id, V(current.RowVersion), "Mở nhầm"))).Value.Probation.Status);
        var second = (await _app.Send(new OpenProbationCommand(_employee, _mentorEmployee, Today, Today.AddDays(30)))).Value;

        // Không đạt: quyết định nghỉ việc đã duyệt, hiệu lực hôm nay → Failed ngay; đánh giá không bắt buộc; quyết định không dùng lại được.
        var termination = await DecisionAsync("Nghi_Viec", Today);
        var failed = (await _app.Send(new ConcludeProbationCommand(second.Probation.Id, V(second.RowVersion), termination, null))).Value;
        Assert.Equal(("Failed", "Failed"), (failed.Probation.Probation.Status, failed.Probation.Outcome));
        Assert.Equal(0, await Remind()); // đã kết luận – không nhắc
    }

    public void Dispose() => _app.Dispose();
}
