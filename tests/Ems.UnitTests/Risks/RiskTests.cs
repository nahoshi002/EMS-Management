using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Cases.Application;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Projects.Application.Plans;
using Ems.Modules.Projects.Application.Reports;
using Ems.Modules.Projects.Application.Tasks;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Risks.Application;
using Ems.Modules.Risks.Application.Actions;
using Ems.Modules.Risks.Application.Incidents;
using Ems.Modules.Risks.Application.Registers;
using Ems.Modules.Risks.Application.Reports;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.Risks;

/// <summary>
/// RSK FR-RSK-001..006, UAT-101..106, BR-RSK-01, NV-07, AC15, SQ10, AC07 qua pipeline thật và quy trình SYS thật (Decide + Worker).
/// Đồng hồ: 10/11/2026 10:00 giờ Việt Nam. Tiêu chí TC-2026: thang 5×5; Thap ≤ 4, Trung_Binh ≤ 9 (chấp nhận được), Cao ≤ 25 (vượt ngưỡng).
/// </summary>
public sealed class RiskTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _approver, _owner, _doer, _verifier, _analyst;
    private int _documents;

    private static readonly DateOnly Today = new(2026, 11, 10);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _author = _app.User.UserId;
        _owner = (await _app.Send(new CreateUserCommand("rr01", "Employee", null, null))).Value.Id;
        _doer = (await _app.Send(new CreateUserCommand("kp01", "Employee", null, null))).Value.Id;
        _verifier = (await _app.Send(new CreateUserCommand("kt01", "Employee", null, null))).Value.Id;
        _analyst = (await _app.Send(new CreateUserCommand("pt01", "Employee", null, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-rsk", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        foreach (var type in new[] { "Risk_Review", "Corrective_Action", "Project_Baseline" })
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

    private Task<Result<RiskDetailDto>> CreateRiskAsync(string code, string cause = "Nguồn điện không ổn định") =>
        _app.Send(new CreateRiskCommand(code, $"Rủi ro {code}", _owner, "Phòng mổ tầng 3", cause, "Gián đoạn phẫu thuật"));

    private async Task<RiskDetailDto> GetRiskAsync(Guid id) => (await _app.Send(new GetRiskQuery(id))).Value;

    private async Task<RiskDetailDto> AssessAsync(Guid id, int likelihood, int impact)
    {
        var result = await _app.Send(new AssessRiskCommand(id, V((await GetRiskAsync(id)).RowVersion), likelihood, impact));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<CorrectiveActionDetailViewDto> ActionAsync(Guid? riskId, Guid? incidentId, Guid? owner = null, DateOnly? due = null,
        decimal? cost = 2_000_000m, Guid? task = null)
    {
        var result = await _app.Send(new CreateCorrectiveActionCommand(riskId, incidentId, task, owner ?? _doer, due ?? Today.AddDays(30), "Lắp UPS",
            "Lắp bộ lưu điện cho phòng mổ", cost, cost is null ? null : "VND"));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<CorrectiveActionDetailViewDto> GetActionAsync(Guid id) => (await _app.Send(new GetCorrectiveActionQuery(id))).Value;

    private async Task EvidenceAsync(string sourceType, Guid sourceId)
    {
        var document = (await _app.Send(new CreateDocumentCommand($"BC-{++_documents}", "Biên bản", "Bien_Ban", "Noi_Bo"))).Value.Id;
        Assert.True((await _app.Send(new CreateDocumentLinkCommand(document, sourceType, sourceId, "Theo_Nguon"))).IsSuccess);
    }

    private Task<Result<IncidentDetailDto>> ReportAsync(Guid? caseId = null, Guid? equipmentId = null, DateTimeOffset? at = null) =>
        _app.Send(new CreateIncidentCommand(equipmentId, caseId, at ?? _app.Clock.Now.AddHours(-2), "Mất điện phòng mổ 15 phút", "Hoãn 1 ca mổ",
            "Chuyển sang máy phát"));

    private async Task<IncidentDetailDto> GetIncidentAsync(Guid id) => (await _app.Send(new GetIncidentQuery(id))).Value;

    /// <summary>Rủi ro đã duyệt quyết định xử lý với một hành động đang mở.</summary>
    private async Task<(RiskDetailDto Risk, CorrectiveActionDetailViewDto Action)> TreatingAsync(string code)
    {
        var risk = (await CreateRiskAsync(code)).Value;
        await AssessAsync(risk.Risk.Id, 4, 4);
        var action = await ActionAsync(risk.Risk.Id, null);
        var submitted = await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Treat", "Lắp UPS", null));
        Assert.True(submitted.IsSuccess, submitted.IsFailure ? submitted.Error.Code : null);
        await Decide(submitted.Value.Id, WorkflowTaskDecision.Approved);
        return (await GetRiskAsync(risk.Risk.Id), await GetActionAsync(action.Action.Id));
    }

    /// <summary>Chủ trì bắt đầu và báo hoàn thành kèm bằng chứng.</summary>
    private async Task<CorrectiveActionDetailViewDto> CompleteAsync(Guid actionId, decimal? actualCost = 1_800_000m)
    {
        await EvidenceAsync("Corrective_Action", actionId);
        var me = _app.User.UserId;
        _app.User.UserId = (await GetActionAsync(actionId)).Action.OwnerUserId;
        var action = await GetActionAsync(actionId);
        if (action.Action.Status == "Open") action = (await _app.Send(new StartCorrectiveActionCommand(actionId, V(action.RowVersion)))).Value;
        var completed = await _app.Send(new CompleteCorrectiveActionCommand(actionId, V(action.RowVersion), "Đã lắp và chạy thử", actualCost, "VND"));
        Assert.True(completed.IsSuccess, completed.IsFailure ? completed.Error.Code : null);
        _app.User.UserId = me;
        return completed.Value;
    }

    private async Task<CorrectiveActionDetailViewDto> VerifyAsync(Guid actionId, bool effective, DateOnly? newDue = null)
    {
        var me = _app.User.UserId;
        _app.User.UserId = _verifier;
        var result = await _app.Send(new VerifyCorrectiveActionCommand(actionId, V((await GetActionAsync(actionId)).RowVersion), effective,
            effective ? "Không mất điện trong 30 ngày theo dõi" : "Vẫn mất điện khi chuyển nguồn", newDue));
        _app.User.UserId = me;
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    // ---- FR-RSK-001 nhận diện, liên kết (UAT-101, cases 1–2) ----

    [Fact]
    public async Task UAT101_risk_records_context_cause_consequence_owner_and_links_process_equipment_project_department()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-01")).Value;
        Assert.Equal(("Identified", "Nguồn điện không ổn định", "Gián đoạn phẫu thuật"), (risk.Risk.Status, risk.Content.Cause, risk.Content.Consequence));
        Assert.Equal(ErrorType.Conflict, (await CreateRiskAsync("RR-01")).Error.Type); // mã duy nhất trong công ty
        Assert.Equal(ErrorType.Validation, (await CreateRiskAsync("RR-02", cause: " ")).Error.Type); // thiếu nguyên nhân
        // Chủ sở hữu phải là tài khoản đang hoạt động.
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateRiskCommand("RR-03", "x", Guid.NewGuid(), "a", "b", "c"))).Error.Type);

        var type = (await _app.Send(new CreateEquipmentTypeCommand("UPS", "Bộ lưu điện"))).Value.Id;
        var equipment = (await _app.Send(new CreateEquipmentCommand(type, "TB-01", "UPS phòng mổ", "M1", "SN-1"))).Value.Id;
        var definition = await _app.Sys(db => db.WorkflowDefinitions.Select(d => d.Id).FirstAsync());
        var project = (await _app.Send(new CreateProjectCommand("DA-01", "Nâng cấp điện", _owner, Plan()))).Value.Project.Id;
        foreach (var (sourceType, sourceId) in new[] { ("Equipment", equipment), ("Workflow_Definition", definition), ("Project", project) })
            Assert.True((await _app.Send(new AddRiskLinkCommand(risk.Risk.Id, sourceType, sourceId))).IsSuccess, sourceType);
        Assert.Equal("DEPARTMENT_REFERENCE_NOT_FOUND", (await _app.Send(new AddRiskLinkCommand(risk.Risk.Id, "Department", Guid.NewGuid()))).Error.Code);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AddRiskLinkCommand(risk.Risk.Id, "Customer", equipment))).Error.Type);
        Assert.Equal("RSK_LINK_EXISTS", (await _app.Send(new AddRiskLinkCommand(risk.Risk.Id, "Equipment", equipment))).Error.Code);
        // Không xem được nguồn (thiếu quyền AST) → coi như không tồn tại.
        _app.Permissions.Denied.Add("AST.Equipment.Read");
        var other = (await CreateRiskAsync("RR-04")).Value;
        Assert.Equal("EQUIPMENT_REFERENCE_NOT_FOUND", (await _app.Send(new AddRiskLinkCommand(other.Risk.Id, "Equipment", equipment))).Error.Code);
        _app.Permissions.Denied.Clear();

        var detail = await GetRiskAsync(risk.Risk.Id);
        Assert.Equal(3, detail.Links.Count);
        var removed = await _app.Send(new RemoveRiskLinkCommand(detail.Links.Single(l => l.SourceType == "Equipment").Id));
        Assert.Equal("Removed", removed.Value.Links.Single(l => l.SourceType == "Equipment").Status); // không xóa cứng
    }

    private static SavePlanRequest Plan() =>
        new("Ổn định nguồn điện", "Phòng mổ", "UPS", new DateOnly(2026, 11, 1), new DateOnly(2027, 3, 31), null, null, null,
            [new PlanMilestoneInput(null, "Lắp đặt xong", new DateOnly(2026, 12, 15))]);

    // ---- FR-RSK-002 tiêu chí có phiên bản (UAT-102, cases 3–5, 14) ----

    [Fact]
    public async Task UAT102_assessment_uses_versioned_scale_and_keeps_history_when_scale_changes()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-10")).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AssessRiskCommand(risk.Risk.Id, V(risk.RowVersion), 6, 1))).Error.Type); // ngoài thang
        Assert.Equal(ErrorType.PreconditionFailed, (await _app.Send(new AssessRiskCommand(risk.Risk.Id, V(Convert.ToBase64String(new byte[8])), 1, 1)))
            .Error.Type); // If-Match cũ

        var assessed = await AssessAsync(risk.Risk.Id, 3, 4);
        Assert.Equal(("Assessed", "TC-2026", "Cao", 12, false), (assessed.Risk.Status, assessed.Latest!.Assessment.CriteriaVersion,
            assessed.Latest.Assessment.ResidualLevel, assessed.Latest.Score, assessed.Latest.Acceptable));
        Assert.True(assessed.AboveThreshold);

        // Đổi thang: thêm phiên bản mới (3×3), đặt hiện hành. Đánh giá cũ giữ phiên bản và mức.
        var options = await _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<IOptions<RiskOptions>>().Value));
        options.Criteria.Add(new RiskCriteriaOption
        {
            Version = "TC-2027", LikelihoodMax = 3, ImpactMax = 3,
            Levels = [new() { Code = "Chap_Nhan", MaxScore = 4, Acceptable = true }, new() { Code = "Khong_Chap_Nhan", MaxScore = 9, Acceptable = false }],
        });
        options.CurrentCriteriaVersion = "TC-2027";
        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AssessRiskCommand(risk.Risk.Id, V(assessed.RowVersion), 4, 1))).Error.Type);
        var again = await AssessAsync(risk.Risk.Id, 2, 2);
        Assert.Equal(("TC-2027", "Chap_Nhan"), (again.Latest!.Assessment.CriteriaVersion, again.Latest.Assessment.ResidualLevel));
        var old = again.Assessments.Single(a => a.Assessment.CriteriaVersion == "TC-2026");
        Assert.Equal(("Cao", 12, false), (old.Assessment.ResidualLevel, old.Score, old.Acceptable));

        options.CurrentCriteriaVersion = null;
        Assert.Equal("RSK_CRITERIA_NOT_CONFIGURED", (await _app.Send(new AssessRiskCommand(risk.Risk.Id, V(again.RowVersion), 1, 1))).Error.Code);
        // Bảng chỉ thêm: không có lệnh sửa/xóa đánh giá (AGENTS quy tắc 10).
        Assert.DoesNotContain(typeof(AssessRiskCommand).Assembly.GetTypes(), t => t.Name.Contains("RiskAssessment") && t.Name.EndsWith("Command")
                                                                                       && (t.Name.StartsWith("Update") || t.Name.StartsWith("Delete")));
    }

    // ---- FR-RSK-003 quyết định chấp nhận (UAT-103, cases 6–7, 10, 12) ----

    [Fact]
    public async Task UAT103_accept_decision_goes_through_SYS_even_above_threshold_and_reassessment_starts_new_cycle()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-20")).Value;
        Assert.Equal("RSK_NOT_ASSESSED", (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Accept", null, Today.AddMonths(3)))).Error.Code);
        await AssessAsync(risk.Risk.Id, 5, 5); // vượt ngưỡng
        Assert.Equal(ErrorType.Validation, (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Accept", null, null))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Accept", null, Today.AddDays(-1)))).Error.Type);

        var submitted = (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Accept", "Chi phí xử lý vượt lợi ích", Today.AddMonths(3)))).Value;
        var pending = await GetRiskAsync(risk.Risk.Id);
        Assert.Equal("Pending_Decision", pending.Risk.Status);
        // Đang chờ duyệt: không sửa, không đánh giá.
        Assert.Equal("RSK_RISK_LOCKED", (await _app.Send(new AssessRiskCommand(risk.Risk.Id, V(pending.RowVersion), 1, 1))).Error.Code);
        Assert.Equal("RSK_RISK_LOCKED", (await _app.Send(new UpdateRiskCommand(risk.Risk.Id, V(pending.RowVersion), "x", _owner, "a", "b", "c"))).Error.Code);

        await Decide(submitted.Id, WorkflowTaskDecision.Rejected);
        var rejected = await GetRiskAsync(risk.Risk.Id);
        Assert.Equal(("Assessed", "Rejected"), (rejected.Risk.Status, rejected.Reviews[0].Status));

        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        submitted = (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Accept", "Lãnh đạo chấp nhận", Today.AddMonths(3)))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var accepted = await GetRiskAsync(risk.Risk.Id);
        Assert.Equal(("Monitoring", "Approved", Today.AddMonths(3)), (accepted.Risk.Status, accepted.Reviews[0].Status, accepted.NextReviewDate));

        // Đến hạn xem lại xuất hiện trong danh sách; đánh giá lại mở chu kỳ mới.
        _app.Clock.Now = _app.Clock.Now.AddMonths(3);
        Assert.Contains((await _app.Send(new ListRisksQuery(new PageRequest(), null, null, true))).Value.Items, r => r.Id == risk.Risk.Id);
        Assert.Equal("Assessed", (await AssessAsync(risk.Risk.Id, 2, 2)).Risk.Status);
    }

    // ---- Ô tìm kiếm danh sách (ui-gaps 2026-11-22: API nhận Search nhưng bỏ qua) ----

    [Fact]
    public async Task List_search_filters_risks_by_code_or_name_incidents_by_content_and_actions_by_title()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-TK1")).Value;
        var other = (await CreateRiskAsync("RR-KHAC")).Value;
        var incident = (await ReportAsync()).Value; // "Mất điện phòng mổ 15 phút" – lưu JSON, chữ có dấu bị mã hóa
        var action = await ActionAsync(risk.Risk.Id, null); // "Lắp UPS"

        Assert.Equal([risk.Risk.Id], (await _app.Send(new ListRisksQuery(new PageRequest(), null, null, false, "TK1"))).Value.Items.Select(r => r.Id));
        Assert.Contains(other.Risk.Id, (await _app.Send(new ListRisksQuery(new PageRequest(), null, null, false, "Rủi ro"))).Value.Items.Select(r => r.Id));
        Assert.Equal([incident.Incident.Id],
            (await _app.Send(new ListIncidentsQuery(new PageRequest(), null, null, null, "điện phòng mổ"))).Value.Items.Select(i => i.Id));
        Assert.Empty((await _app.Send(new ListIncidentsQuery(new PageRequest(), null, null, null, "cháy"))).Value.Items);
        Assert.Equal([action.Action.Id],
            (await _app.Send(new ListCorrectiveActionsQuery(new PageRequest(), null, null, null, false, false, "UPS"))).Value.Items.Select(a => a.Id));
        Assert.Empty((await _app.Send(new ListCorrectiveActionsQuery(new PageRequest(), null, null, null, false, false, "máy phát"))).Value.Items);
    }

    // ---- FR-RSK-003 quyết định xử lý, BR-WF-01 (cases 8–9, 11, 13, 28, 32) ----

    [Fact]
    public async Task UAT103_treat_decision_opens_bundled_actions_and_follow_up_needs_effective_action_and_residual_assessment()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-30")).Value;
        await AssessAsync(risk.Risk.Id, 4, 4);
        Assert.Equal("RSK_NO_DRAFT_ACTIONS", (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Treat", null, null))).Error.Code);
        var action = await ActionAsync(risk.Risk.Id, null);
        Assert.Equal("RSK_ACTION_VIA_RISK_DECISION", (await _app.Send(new SubmitCorrectiveActionCommand(action.Action.Id))).Error.Code);

        var submitted = (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Treat", "Lắp UPS", null))).Value;
        Assert.Equal("Pending_Approval", (await GetActionAsync(action.Action.Id)).Action.Status);
        // BR-WF-01: kết quả duyệt gắn phiên bản cũ không được áp.
        var review = (await GetRiskAsync(risk.Risk.Id)).Reviews[0];
        await _app.WithScope(async sp =>
        {
            await sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Risk_Review").ApplyAsync(
                new WorkflowCompletion(Guid.NewGuid(), "Risk_Review", review.Id, "PHIEN-BAN-CU", WorkflowOutcome.Approved));
            return 0;
        });
        Assert.Equal(("Assessed", "Draft"), ((await GetRiskAsync(risk.Risk.Id)).Risk.Status, (await GetActionAsync(action.Action.Id)).Action.Status));

        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        submitted = (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Treat", "Lắp UPS", null))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var treating = await GetRiskAsync(risk.Risk.Id);
        var opened = await GetActionAsync(action.Action.Id);
        Assert.Equal(("Treating", "Open"), (treating.Risk.Status, opened.Action.Status));
        Assert.Equal(treating.Reviews[0].Id, opened.Detail.RiskReviewId);

        // Còn hành động mở: chưa kết luận theo dõi, chưa đóng rủi ro.
        Assert.Equal("RSK_ACTIONS_STILL_OPEN", (await _app.Send(new FollowUpRiskCommand(risk.Risk.Id, V(treating.RowVersion), null, Today.AddMonths(6))))
            .Error.Code);
        Assert.Equal(ErrorType.Conflict, (await _app.Send(new CloseRiskCommand(risk.Risk.Id, V(treating.RowVersion), "Hết rủi ro"))).Error.Type);

        await CompleteAsync(action.Action.Id);
        await VerifyAsync(action.Action.Id, effective: true);
        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        treating = await GetRiskAsync(risk.Risk.Id);
        Assert.Equal("RSK_RESIDUAL_ASSESSMENT_REQUIRED",
            (await _app.Send(new FollowUpRiskCommand(risk.Risk.Id, V(treating.RowVersion), null, Today.AddMonths(6)))).Error.Code);
        var residual = await AssessAsync(risk.Risk.Id, 1, 3);
        Assert.Equal("Treating", residual.Risk.Status); // đánh giá trong lúc xử lý không đổi trạng thái
        var monitored = (await _app.Send(new FollowUpRiskCommand(risk.Risk.Id, V(residual.RowVersion), "Còn rủi ro thấp", Today.AddMonths(6)))).Value;
        Assert.Equal(("Monitoring", "Follow_Up", "Recorded"), (monitored.Risk.Status, monitored.Reviews[0].Decision, monitored.Reviews[0].Status));

        Assert.Equal(ErrorType.Validation, (await _app.Send(new CloseRiskCommand(risk.Risk.Id, V(monitored.RowVersion), " "))).Error.Type);
        Assert.Equal("Closed", (await _app.Send(new CloseRiskCommand(risk.Risk.Id, V(monitored.RowVersion), "Thay hệ thống điện"))).Value.Risk.Status);
    }

    // ---- FR-RSK-004 sự cố, NV-07 (UAT-104, cases 15–16, 19, 24) ----

    [Fact]
    public async Task UAT104_incident_is_separate_record_linked_many_to_many_with_risks()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await ReportAsync(at: _app.Clock.Now.AddMinutes(5))).Error.Type); // BR-RSK-01: đã xảy ra
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateIncidentCommand(null, null, _app.Clock.Now, "Mất điện", " ", "Máy phát"))).Error.Type);
        Assert.Equal("EQUIPMENT_REFERENCE_NOT_FOUND", (await ReportAsync(equipmentId: Guid.NewGuid())).Error.Code);

        var type = (await _app.Send(new CreateEquipmentTypeCommand("UPS", "Bộ lưu điện"))).Value.Id;
        var equipment = (await _app.Send(new CreateEquipmentCommand(type, "TB-02", "UPS", "M1", "SN-2"))).Value;
        var incident = (await ReportAsync(equipmentId: equipment.Id)).Value;
        Assert.Equal(("Reported", "Hoãn 1 ca mổ", "Chuyển sang máy phát"), (incident.Incident.Status, incident.Content.Impact, incident.Content.InitialResponse));
        // Sự cố không tự đổi trạng thái thiết bị (việc dừng máy vẫn qua yêu cầu bảo trì AST).
        var after = await _app.Asset(db => db.Equipment.SingleAsync(e => e.Id == equipment.Id));
        Assert.Equal((equipment.TechnicalStatus, equipment.LifecycleStatus), (after.TechnicalStatus.ToString(), after.LifecycleStatus.ToString()));

        var first = (await CreateRiskAsync("RR-40")).Value;
        var second = (await CreateRiskAsync("RR-41")).Value;
        Assert.True((await _app.Send(new LinkRiskIncidentCommand(first.Risk.Id, incident.Incident.Id))).IsSuccess);
        Assert.True((await _app.Send(new LinkRiskIncidentCommand(second.Risk.Id, incident.Incident.Id))).IsSuccess);
        var other = (await ReportAsync()).Value;
        Assert.True((await _app.Send(new LinkRiskIncidentCommand(first.Risk.Id, other.Incident.Id))).IsSuccess);
        Assert.Equal("RSK_LINK_EXISTS", (await _app.Send(new LinkRiskIncidentCommand(first.Risk.Id, incident.Incident.Id))).Error.Code);
        Assert.Equal(2, (await GetIncidentAsync(incident.Incident.Id)).Risks.Count);
        Assert.Equal(2, (await GetRiskAsync(first.Risk.Id)).Incidents.Count);
        var link = (await GetRiskAsync(second.Risk.Id)).Incidents.Single();
        Assert.Equal("Removed", (await _app.Send(new UnlinkRiskIncidentCommand(link.Id))).Value.Incidents.Single().Status);

        // Hủy: chỉ khi mới ghi nhận, có lý do.
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CancelIncidentCommand(other.Incident.Id, V(other.RowVersion), " "))).Error.Type);
        Assert.Equal("Cancelled", (await _app.Send(new CancelIncidentCommand(other.Incident.Id, V(other.RowVersion), "Ghi nhầm"))).Value.Incident.Status);
        var investigating = (await _app.Send(new InvestigateIncidentCommand(incident.Incident.Id, V(incident.RowVersion)))).Value;
        Assert.Equal("RSK_WRONG_STATUS", (await _app.Send(new CancelIncidentCommand(incident.Incident.Id, V(investigating.RowVersion), "x"))).Error.Code);
    }

    // ---- FR-RSK-005 phân tích nguyên nhân (UAT-105, cases 20–23) ----

    [Fact]
    public async Task UAT105_analysis_needs_root_cause_conclusion_evidence_and_confirmation_by_another_person()
    {
        await SeedAsync();
        var incident = (await ReportAsync()).Value;
        var id = incident.Incident.Id;
        incident = (await _app.Send(new InvestigateIncidentCommand(id, V(incident.RowVersion)))).Value;
        _app.User.UserId = _analyst;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new SubmitIncidentAnalysisCommand(id, V(incident.RowVersion), "Hỏng bộ chuyển nguồn", " "))).Error
            .Type);
        Assert.Equal("RSK_EVIDENCE_REQUIRED", (await _app.Send(new SubmitIncidentAnalysisCommand(id, V(incident.RowVersion), "Hỏng bộ chuyển nguồn",
            "Thay ATS"))).Error.Code);
        await EvidenceAsync("Incident", id);
        incident = (await _app.Send(new SubmitIncidentAnalysisCommand(id, V(incident.RowVersion), "Hỏng bộ chuyển nguồn", "Thay ATS"))).Value;
        Assert.Equal(("Pending_Confirmation", _analyst), (incident.Incident.Status, incident.Analysis!.AnalystUserId));
        Assert.Equal("RSK_INCIDENT_LOCKED", (await _app.Send(new UpdateIncidentCommand(id, V(incident.RowVersion), _app.Clock.Now, "a", "b", "c"))).Error.Code);

        // Người phân tích không tự xác nhận.
        Assert.Equal("RSK_SELF_CONFIRM", (await _app.Send(new ConfirmIncidentAnalysisCommand(id, V(incident.RowVersion)))).Error.Code);
        _app.User.UserId = _author;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new ReturnIncidentAnalysisCommand(id, V(incident.RowVersion), " "))).Error.Type);
        incident = (await _app.Send(new ReturnIncidentAnalysisCommand(id, V(incident.RowVersion), "Thiếu số liệu ghi điện áp"))).Value;
        Assert.Equal("Investigating", incident.Incident.Status);
        Assert.Equal("RSK_WRONG_STATUS", (await _app.Send(new CloseIncidentCommand(id, V(incident.RowVersion)))).Error.Code);

        _app.User.UserId = _analyst;
        incident = (await _app.Send(new SubmitIncidentAnalysisCommand(id, V(incident.RowVersion), "Hỏng ATS do quá tải", "Thay ATS, phân tải"))).Value;
        _app.User.UserId = _author;
        _app.Permissions.Denied.Add(RiskPermissions.IncidentConfirm);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ConfirmIncidentAnalysisCommand(id, V(incident.RowVersion)))).Error.Type);
        _app.Permissions.Denied.Clear();
        incident = (await _app.Send(new ConfirmIncidentAnalysisCommand(id, V(incident.RowVersion)))).Value;
        Assert.Equal("Resolved", incident.Incident.Status);

        // AC07: đóng sự cố là kết quả riêng – hành động chưa đạt vẫn mở.
        var action = await ActionAsync(null, id);
        var submitted = (await _app.Send(new SubmitCorrectiveActionCommand(action.Action.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        incident = (await _app.Send(new CloseIncidentCommand(id, V((await GetIncidentAsync(id)).RowVersion)))).Value;
        Assert.Equal(("Closed", "Open"), (incident.Incident.Status, Assert.Single(incident.Actions).Status));
    }

    // ---- FR-RSK-006 khắc phục và kiểm tra hiệu quả (UAT-106, cases 25, 27, 29, 31–34) ----

    [Fact]
    public async Task UAT106_closing_action_needs_evidence_and_effectiveness_check_by_someone_other_than_owner()
    {
        await SeedAsync();
        var incident = (await ReportAsync()).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCorrectiveActionCommand(null, null, null, _doer, Today, "x", "y", null, null))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCorrectiveActionCommand(null, incident.Incident.Id, null, _doer, Today.AddDays(-1), "x",
            "y", null, null))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCorrectiveActionCommand(null, incident.Incident.Id, null, _doer, Today, "x", "y", -1m,
            "VND"))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCorrectiveActionCommand(null, incident.Incident.Id, null, _doer, Today, "x", "y", 5m,
            null))).Error.Type);

        // Hành động của sự cố không gắn rủi ro: trình SYS riêng; từ chối → nháp.
        var action = await ActionAsync(null, incident.Incident.Id, cost: 3_000_000m);
        var id = action.Action.Id;
        var submitted = (await _app.Send(new SubmitCorrectiveActionCommand(id))).Value;
        Assert.Equal("RSK_ACTION_NOT_DRAFT", (await _app.Send(new UpdateCorrectiveActionCommand(id, V((await GetActionAsync(id)).RowVersion), null, _doer,
            Today, "x", "y", null, null))).Error.Code);
        await Decide(submitted.Id, WorkflowTaskDecision.Rejected);
        Assert.Equal("Draft", (await GetActionAsync(id)).Action.Status);
        submitted = (await _app.Send(new SubmitCorrectiveActionCommand(id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var open = await GetActionAsync(id);
        Assert.Equal("Open", open.Action.Status);

        // Chỉ chủ trì bắt đầu/báo hoàn thành; không đóng trực tiếp.
        Assert.Equal("RSK_NOT_ACTION_OWNER", (await _app.Send(new StartCorrectiveActionCommand(id, V(open.RowVersion)))).Error.Code);
        _app.User.UserId = _verifier;
        Assert.Equal("RSK_ACTION_NOT_COMPLETED", (await _app.Send(new VerifyCorrectiveActionCommand(id, V(open.RowVersion), true, "Đạt", null))).Error.Code);
        _app.User.UserId = _doer;
        var started = (await _app.Send(new StartCorrectiveActionCommand(id, V(open.RowVersion)))).Value;
        Assert.Equal("RSK_EVIDENCE_REQUIRED", (await _app.Send(new CompleteCorrectiveActionCommand(id, V(started.RowVersion), "Xong", null, null))).Error.Code);
        _app.User.UserId = _author;
        var completed = await CompleteAsync(id, actualCost: 2_500_000m);
        Assert.Equal(("Completed", 2_500_000m, "Đã lắp và chạy thử"), (completed.Action.Status, completed.Detail.ActualCost, completed.Detail.CompletionNote));

        // Chủ trì tự kiểm tra → 403; thiếu quyền kiểm tra → 403.
        _app.User.UserId = _doer;
        Assert.Equal("RSK_SELF_VERIFY", (await _app.Send(new VerifyCorrectiveActionCommand(id, V(completed.RowVersion), true, "Đạt", null))).Error.Code);
        _app.User.UserId = _verifier;
        _app.Permissions.Denied.Add(RiskPermissions.ActionVerify);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new VerifyCorrectiveActionCommand(id, V(completed.RowVersion), true, "Đạt", null))).Error.Type);
        _app.Permissions.Denied.Clear();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new VerifyCorrectiveActionCommand(id, V(completed.RowVersion), false, "Chưa đạt", null))).Error.Type);
        _app.User.UserId = _author;

        var redo = await VerifyAsync(id, effective: false, newDue: Today.AddDays(14));
        Assert.Equal(("In_Progress", Today.AddDays(14), "Vẫn mất điện khi chuyển nguồn"), (redo.Action.Status, redo.Action.DueDate,
            redo.Action.EffectivenessResult));
        await CompleteAsync(id);
        var closed = await VerifyAsync(id, effective: true);
        Assert.Equal(("Closed", "Không mất điện trong 30 ngày theo dõi"), (closed.Action.Status, closed.Action.EffectivenessResult));
    }

    [Fact]
    public async Task Reschedule_and_cancel_need_reason_and_overdue_actions_are_flagged()
    {
        await SeedAsync();
        var (_, action) = await TreatingAsync("RR-50");
        Assert.Equal(ErrorType.Validation, (await _app.Send(new RescheduleCorrectiveActionCommand(action.Action.Id, V(action.RowVersion), Today.AddDays(60), " ")))
            .Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new RescheduleCorrectiveActionCommand(action.Action.Id, V(action.RowVersion), Today.AddDays(-1),
            "Chờ hàng"))).Error.Type);
        var moved = (await _app.Send(new RescheduleCorrectiveActionCommand(action.Action.Id, V(action.RowVersion), Today.AddDays(5), "Chờ hàng"))).Value;
        Assert.Equal(Today.AddDays(5), moved.Action.DueDate);

        _app.Clock.Now = _app.Clock.Now.AddDays(6);
        Assert.True((await GetActionAsync(action.Action.Id)).Overdue);
        Assert.Contains((await _app.Send(new ListCorrectiveActionsQuery(new PageRequest(), null, null, null, false, true))).Value.Items,
            a => a.Id == action.Action.Id && a.Overdue);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CancelCorrectiveActionCommand(action.Action.Id, V(moved.RowVersion), " "))).Error.Type);
        Assert.Equal("Cancelled", (await _app.Send(new CancelCorrectiveActionCommand(action.Action.Id, V(moved.RowVersion), "Thay bằng phương án khác")))
            .Value.Action.Status);
    }

    // ---- PRJ (cases 26, 30, 38) ----

    [Fact]
    public async Task Action_assigned_to_project_task_needs_active_project_and_completing_task_does_not_close_action()
    {
        await SeedAsync();
        var draftProject = (await _app.Send(new CreateProjectCommand("DA-10", "Nâng cấp điện", _owner, Plan()))).Value;
        var draftTask = (await _app.Send(new CreateProjectTaskCommand(draftProject.Project.Id, null, "Lắp UPS", _doer, null))).Value;
        var risk = (await CreateRiskAsync("RR-60")).Value;
        await AssessAsync(risk.Risk.Id, 4, 4);
        Assert.Equal("PROJECT_TASK_REFERENCE_NOT_FOUND", (await _app.Send(new CreateCorrectiveActionCommand(risk.Risk.Id, null, Guid.NewGuid(), _doer, Today, "x",
            "y", null, null))).Error.Code);
        Assert.Equal("RSK_PROJECT_NOT_ACTIVE", (await _app.Send(new CreateCorrectiveActionCommand(risk.Risk.Id, null, draftTask.Task.Id, _doer, Today, "x", "y",
            null, null))).Error.Code);

        var submitted = (await _app.Send(new SubmitProjectCommand(draftProject.Project.Id))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var action = await ActionAsync(risk.Risk.Id, null, task: draftTask.Task.Id);
        Assert.True((await _app.Send(new AddRiskLinkCommand(risk.Risk.Id, "Project", draftProject.Project.Id))).IsSuccess);
        var decision = (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Treat", null, null))).Value;
        await Decide(decision.Id, WorkflowTaskDecision.Approved);

        // Hoàn thành công việc dự án không tự đóng hành động (AC15, SQ13).
        await _app.Prj(async db =>
        {
            var task = await db.ProjectTasks.SingleAsync(t => t.Id == draftTask.Task.Id);
            db.Entry(task).Property(t => t.Status).CurrentValue = Ems.Modules.Projects.Domain.ProjectTaskStatus.Completed;
            return await db.SaveChangesAsync();
        });
        Assert.Equal("Open", (await GetActionAsync(action.Action.Id)).Action.Status);

        // PRJ đọc rủi ro gắn dự án và hành động trên công việc của dự án (WF10).
        var view = (await _app.Send(new GetProjectRisksQuery(draftProject.Project.Id))).Value;
        Assert.Equal(("RR-60", "Cao"), (Assert.Single(view.Risks).Code, view.Risks[0].Level));
        Assert.Equal(action.Action.Id, Assert.Single(view.Actions).Id);
    }

    // ---- CASE liên thông, hạn chế (cases 17–18, 37) ----

    [Fact]
    public async Task Incident_from_working_case_is_shown_on_case_and_hidden_with_restricted_case()
    {
        await SeedAsync();
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Người gửi", null, null, null, null, null))).Value.Id;
        var requester = (await _app.Send(new CreateUserCommand("nv01", "Employee", employee, null))).Value.Id;
        _app.User.UserId = requester;
        var draft = (await _app.Send(new CreateCaseCommand(null, "Khieu_Nai", "Thuong", "Restricted", "Mất điện khi đang mổ"))).Value;
        _app.User.UserId = _author;
        Assert.Equal("RSK_CASE_NOT_WORKING", (await ReportAsync(caseId: draft.Case.Id)).Error.Code); // hồ sơ nháp
        _app.User.UserId = requester;
        await _app.Send(new ReceiveCaseCommand(draft.Case.Id, V(draft.RowVersion)));
        _app.User.UserId = _author;
        Assert.Equal("CASE_REFERENCE_NOT_FOUND", (await ReportAsync(caseId: Guid.NewGuid())).Error.Code);

        var incident = (await ReportAsync(caseId: draft.Case.Id)).Value;
        var action = await ActionAsync(null, incident.Incident.Id);
        var shown = (await _app.Send(new GetCaseQuery(draft.Case.Id))).Value;
        Assert.Equal(action.Action.Id, Assert.Single(Assert.Single(shown.Incidents).Actions).Id);
        _app.User.UserId = requester;
        Assert.Empty((await _app.Send(new GetCaseQuery(draft.Case.Id))).Value.Incidents); // người gửi không thấy

        // Người không xem được hồ sơ hạn chế không thấy sự cố (trừ quyền riêng RSK).
        _app.User.UserId = _doer;
        _app.Permissions.Denied.Add(CasePermissions.CaseReadRestricted);
        _app.Permissions.Denied.Add(RiskPermissions.IncidentReadRestricted);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetIncidentQuery(incident.Incident.Id))).Error.Type);
        Assert.DoesNotContain((await _app.Send(new ListIncidentsQuery(new PageRequest(), null, null, null))).Value.Items, i => i.Id == incident.Incident.Id);
        Assert.Contains((await _app.Send(new ListCorrectiveActionsQuery(new PageRequest(), null, null, null, true, false))).Value.Items,
            a => a.Id == action.Action.Id); // chủ trì vẫn thấy hành động của mình
        _app.Permissions.Denied.Remove(RiskPermissions.IncidentReadRestricted);
        Assert.True((await _app.Send(new GetIncidentQuery(incident.Incident.Id))).IsSuccess);
        _app.Permissions.Denied.Clear();
    }

    // ---- Phạm vi, ADMIN (cases 35–36) ----

    [Fact]
    public async Task Scope_self_department_assigned_and_no_permission()
    {
        await SeedAsync();
        var mine = (await CreateRiskAsync("RR-70")).Value; // chủ sở hữu _owner
        var others = (await _app.Send(new CreateRiskCommand("RR-71", "Khác", _verifier, "a", "b", "c"))).Value;
        var incident = (await ReportAsync()).Value;

        _app.User.UserId = _owner;
        _app.Permissions.Scopes[RiskPermissions.RiskRead] = [new PermissionScope(ScopeTypes.Self, null)];
        var visible = (await _app.Send(new ListRisksQuery(new PageRequest(), null, null, false))).Value.Items.Select(r => r.Id).ToList();
        Assert.Equal([mine.Risk.Id], visible);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetRiskQuery(others.Risk.Id))).Error.Type);
        _app.Permissions.Scopes[RiskPermissions.RiskRead] = [new PermissionScope(ScopeTypes.AssignedRecord, others.Risk.Id)];
        Assert.Equal([others.Risk.Id], (await _app.Send(new ListRisksQuery(new PageRequest(), null, null, false))).Value.Items.Select(r => r.Id).ToList());
        _app.Permissions.Scopes[RiskPermissions.IncidentRead] = [new PermissionScope(ScopeTypes.Self, null)];
        Assert.Empty((await _app.Send(new ListIncidentsQuery(new PageRequest(), null, null, null))).Value.Items); // không do mình lập

        // Không được cấp quyền RSK (vd ADMIN – BR-IAM-02) → 403.
        _app.Permissions.Scopes.Clear();
        _app.Permissions.AllowAll = false;
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetRiskQuery(mine.Risk.Id))).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetIncidentQuery(incident.Incident.Id))).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetRiskReportQuery(Today, Today))).Error.Type);
        _app.Permissions.AllowAll = true;

        // Công ty khác → không thấy.
        _app.User.CompanyId = Guid.NewGuid();
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetRiskQuery(mine.Risk.Id))).Error.Type);
    }

    // ---- API-RSK-06 báo cáo (case 39), Audit/Outbox (case 40) ----

    [Fact]
    public async Task Report_shows_levels_unapproved_above_threshold_reviews_due_incidents_actions_and_costs()
    {
        await SeedAsync();
        var open = (await CreateRiskAsync("RR-80")).Value;
        await AssessAsync(open.Risk.Id, 5, 4); // Cao, chưa có quyết định
        var low = (await CreateRiskAsync("RR-81")).Value;
        await AssessAsync(low.Risk.Id, 1, 2); // Thap
        var accepted = (await CreateRiskAsync("RR-82")).Value;
        await AssessAsync(accepted.Risk.Id, 2, 2);
        var decision = (await _app.Send(new SubmitRiskDecisionCommand(accepted.Risk.Id, V((await GetRiskAsync(accepted.Risk.Id)).RowVersion), "Accept", null, Today.AddDays(10)))).Value;
        await Decide(decision.Id, WorkflowTaskDecision.Approved);
        var (_, treated) = await TreatingAsync("RR-83");
        await ReportAsync();

        var report = (await _app.Send(new GetRiskReportQuery(Today, Today.AddDays(30)))).Value;
        Assert.Equal(["RR-80"], report.AboveThresholdWithoutDecision.Select(r => r.Code));
        Assert.Equal(["RR-82"], report.ReviewsDue.Select(r => r.Code));
        Assert.Equal(2, report.RisksByLevel.Single(l => l.Key == "Cao").Count);
        Assert.Equal((1, 1, 0), (report.IncidentsInPeriod, report.ActionsOpen, report.ActionsOverdue));
        Assert.Equal(new RiskCostDto("VND", 2_000_000m, 0m), Assert.Single(report.Costs));
        Assert.Equal(ErrorType.Validation, (await _app.Send(new GetRiskReportQuery(Today, Today.AddDays(-1)))).Error.Type);

        // Ghi dữ liệu + Audit_Log cùng giao dịch: đổi hạn có lý do ghi dấu vết.
        await _app.Send(new RescheduleCorrectiveActionCommand(treated.Action.Id, V(treated.RowVersion), Today.AddDays(40), "Chờ hàng"));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Corrective_Action" && a.ResourceId == treated.Action.Id
                                                                     && a.Action == "Reschedule")));
    }

    // ---- Rà soát luồng 2026-12-11: B6, B13, C12 (AC15 hình thoi "Vượt ngưỡng chấp nhận") ----

    [Fact]
    public async Task B13_C12_risk_below_threshold_closes_from_assessed_with_reason()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-C1")).Value;
        var assessed = await AssessAsync(risk.Risk.Id, 1, 3); // 3 – mức Thấp, chấp nhận được
        Assert.Equal(("Assessed", false), (assessed.Risk.Status, assessed.AboveThreshold));
        Assert.Equal("Closed", (await _app.Send(new CloseRiskCommand(risk.Risk.Id, V(assessed.RowVersion), "Đã thay hệ thống điện"))).Value.Risk.Status);
    }

    [Fact]
    public async Task C12_risk_above_threshold_closes_only_after_an_approved_decision()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-C2")).Value;
        var assessed = await AssessAsync(risk.Risk.Id, 5, 5); // vượt ngưỡng
        Assert.True(assessed.AboveThreshold);
        Assert.Equal("RSK_APPROVED_DECISION_REQUIRED",
            (await _app.Send(new CloseRiskCommand(risk.Risk.Id, V(assessed.RowVersion), "Hết rủi ro"))).Error.Code);
        Assert.Equal("Assessed", (await GetRiskAsync(risk.Risk.Id)).Risk.Status);

        var submitted = (await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, V((await GetRiskAsync(risk.Risk.Id)).RowVersion), "Accept",
            "Lãnh đạo chấp nhận", Today.AddMonths(3)))).Value;
        await Decide(submitted.Id, WorkflowTaskDecision.Approved);
        var accepted = await GetRiskAsync(risk.Risk.Id);
        Assert.Equal("Monitoring", accepted.Risk.Status);
        Assert.Equal("Closed", (await _app.Send(new CloseRiskCommand(risk.Risk.Id, V(accepted.RowVersion), "Đã xử lý dứt điểm"))).Value.Risk.Status);
    }

    [Fact]
    public async Task B6_risk_decision_with_stale_row_version_returns_412()
    {
        await SeedAsync();
        var risk = (await CreateRiskAsync("RR-C3")).Value;
        byte[] stale = [9, 9];
        await AssessAsync(risk.Risk.Id, 4, 4);
        var result = await _app.Send(new SubmitRiskDecisionCommand(risk.Risk.Id, stale, "Accept", "x", Today.AddMonths(3)));
        Assert.Equal((ErrorType.PreconditionFailed, "VERSION_MISMATCH"), (result.Error.Type, result.Error.Code));
        Assert.Equal("Assessed", (await GetRiskAsync(risk.Risk.Id)).Risk.Status);
    }

    public void Dispose() => _app.Dispose();
}
