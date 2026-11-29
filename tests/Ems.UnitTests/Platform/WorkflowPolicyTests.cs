using System.Text;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Policies;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Cấu hình bật/tắt trình duyệt, trình ký (chốt 2026-11-28, ADR-0010) – 11 ca kiểm thử luồng văn bản đã duyệt trong kế hoạch.
/// Quy trình văn bản 2 cấp: CAP_1 (người duyệt A) → CAP_2 (người duyệt B).
/// </summary>
public sealed class WorkflowPolicyTests : IDisposable
{
    // Ký số (ca 4) cần ISettingsSecrets – bản giả không có khóa chủ.
    private readonly TestApp _app = new(configure: s => s.AddSingleton<Ems.BuildingBlocks.Application.Settings.ISettingsSecrets>(new NoSecrets()));
    private readonly Guid _author;
    private Guid _a;
    private Guid _b;

    public WorkflowPolicyTests() => _author = _app.User.UserId;

    private async Task<Guid> User(string login) => await _app.Sec(async db =>
    {
        var u = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, login, UserType.Service, null, null);
        db.Users.Add(u);
        await db.SaveChangesAsync();
        return u.Id;
    });

    private async Task TwoLevelProcess()
    {
        _a = await User("duyet1");
        _b = await User("duyet2");
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT-VB", "Duyệt văn bản", "Document"))).Value;
        var draft = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id,
            $$"""{ "steps": [ { "code": "CAP_1", "order": 1, "approver": { "type": "Users", "userIds": ["{{_a}}"] } }, { "code": "CAP_2", "order": 2, "approver": { "type": "Users", "userIds": ["{{_b}}"] } } ] }""",
            _app.Clock.Now.AddDays(-1)))).Value;
        Assert.True((await _app.Send(new ActivateWorkflowVersionCommand(draft.Id, Convert.FromBase64String(draft.RowVersion)))).IsSuccess);
    }

    private async Task<Guid> Draft(string code = "VB-1", bool withFile = true)
    {
        _app.User.UserId = _author;
        var document = (await _app.Send(new CreateDocumentCommand(code, $"Văn bản {code}", "Quy_Trinh", "Noi_Bo"))).Value;
        if (withFile)
            Assert.True((await _app.Send(new UploadDocumentVersionCommand(document.Id, "vb.pdf", new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.7 " + code)), null, null))).IsSuccess);
        return document.Id;
    }

    private async Task<DocumentDto> Doc(Guid id)
    {
        _app.User.UserId = _author;
        return (await _app.Send(new GetDocumentQuery(id))).Value;
    }

    private Task Policy(string mode, int? maxLevels = null) =>
        _app.Send(new SaveWorkflowPolicyCommand("Document", mode, maxLevels, null)).ContinueWith(t => Assert.True(t.Result.IsSuccess, t.Result.IsFailure ? t.Result.Error.Message : null));

    private Task<List<WorkflowTask>> Tasks() => _app.Sys(db => db.WorkflowTasks.OrderBy(t => t.StepCode).ToListAsync());

    private static byte[] V(DocumentDto d) => Convert.FromBase64String(d.RowVersion);

    [Fact]
    public async Task Case01_default_approval_on_and_optional_signing_keep_the_current_flow()
    {
        await TwoLevelProcess();
        var id = await Draft();
        var instance = (await _app.Send(new SubmitDocumentCommand(id))).Value;
        Assert.Equal("In_Review", instance.Status);
        Assert.Equal("Draft", (await Doc(id)).Status);
        foreach (var approver in new[] { _a, _b })
        {
            var task = (await Tasks()).Single(t => t.AssignedUserId == approver);
            _app.User.UserId = approver;
            Assert.True((await _app.Send(new DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null))).IsSuccess);
        }
        await _app.RunWorkflowOutboxAsync();
        var reviewed = await Doc(id);
        Assert.Equal("Reviewed", reviewed.Status);
        Assert.Equal("Published", (await _app.Send(new PublishDocumentCommand(id, V(reviewed)))).Value.Status); // ký không bắt buộc
    }

    [Fact]
    public async Task Case02_approval_off_reviews_the_document_immediately_without_tasks_and_audits_it()
    {
        await TwoLevelProcess();
        await Policy("Off");
        var id = await Draft();
        var instance = (await _app.Send(new SubmitDocumentCommand(id))).Value;
        Assert.Equal("Approved", instance.Status);
        Assert.Equal("Reviewed", (await Doc(id)).Status);
        Assert.Empty(await Tasks());
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Auto_Approve" && a.ResourceId == instance.Id)));
        Assert.Equal(1, await _app.RunWorkflowOutboxAsync()); // kết quả qua Outbox vẫn phát; bộ áp kết quả bỏ qua vì đã Reviewed
        Assert.Equal("Reviewed", (await Doc(id)).Status);
    }

    [Fact]
    public async Task Case03_approval_off_still_runs_business_checks()
    {
        await TwoLevelProcess();
        await Policy("Off");
        var id = await Draft(withFile: false);
        Assert.Equal("DOC_DOCUMENT_HAS_NO_VERSION", (await _app.Send(new SubmitDocumentCommand(id))).Error.Code);
        Assert.Equal("Draft", (await Doc(id)).Status);
    }

    [Fact]
    public async Task Case04_signing_off_blocks_manual_and_digital_signing()
    {
        await TwoLevelProcess();
        await Policy("Off");
        _app.Settings.Values[WorkflowSettingKeys.DocumentSigningMode] = "Off";
        var id = await Draft();
        await _app.Send(new SubmitDocumentCommand(id));
        Assert.Equal("DOC_SIGNING_DISABLED", (await _app.Send(new SignDocumentCommand(id, V(await Doc(id))))).Error.Code);
        Assert.Equal("DOC_SIGNING_DISABLED", (await _app.Send(new StartDocumentSigningCommand(id, "079200001234"))).Error.Code);
    }

    [Fact]
    public async Task Case05_and_06_signing_required_blocks_publishing_until_signed()
    {
        await TwoLevelProcess();
        await Policy("Off");
        _app.Settings.Values[WorkflowSettingKeys.DocumentSigningMode] = "Required";
        var id = await Draft();
        await _app.Send(new SubmitDocumentCommand(id));
        Assert.Equal("DOC_SIGNATURE_REQUIRED", (await _app.Send(new PublishDocumentCommand(id, V(await Doc(id))))).Error.Code);
        var signed = (await _app.Send(new SignDocumentCommand(id, V(await Doc(id))))).Value;
        Assert.Equal("Signed", signed.Status);
        Assert.Equal("Published", (await _app.Send(new PublishDocumentCommand(id, V(signed)))).Value.Status);
    }

    [Fact]
    public async Task Case07_approval_and_signing_off_publish_from_draft_in_one_step()
    {
        await TwoLevelProcess();
        await Policy("Off");
        _app.Settings.Values[WorkflowSettingKeys.DocumentSigningMode] = "Off";
        var id = await Draft();
        var published = await _app.Send(new PublishDirectDocumentCommand(id, V(await Doc(id))));
        Assert.True(published.IsSuccess, published.IsFailure ? published.Error.Code : null);
        Assert.Equal("Published", published.Value.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Auto_Approve")));
        Assert.Equal("Approved", (await _app.Sys(db => db.WorkflowInstances.SingleAsync())).Status.ToString());
    }

    [Fact]
    public async Task Case08_one_step_publish_needs_a_draft_and_approval_off()
    {
        await TwoLevelProcess();
        _app.Settings.Values[WorkflowSettingKeys.DocumentSigningMode] = "Off";
        var id = await Draft();
        Assert.Equal("DOC_APPROVAL_REQUIRED", (await _app.Send(new PublishDirectDocumentCommand(id, V(await Doc(id))))).Error.Code);

        await Policy("Off");
        var published = (await _app.Send(new PublishDirectDocumentCommand(id, V(await Doc(id))))).Value;
        Assert.Equal(ErrorType.Conflict, (await _app.Send(new PublishDirectDocumentCommand(id, V(published)))).Error.Type); // không còn Nháp
    }

    [Fact]
    public async Task Case09_running_process_is_not_auto_approved_after_switching_off()
    {
        await TwoLevelProcess();
        var id = await Draft();
        var instance = (await _app.Send(new SubmitDocumentCommand(id))).Value;
        await Policy("Off");
        Assert.Equal(WorkflowInstanceStatus.In_Review, (await _app.Sys(db => db.WorkflowInstances.SingleAsync(i => i.Id == instance.Id))).Status);
        var task = (await Tasks()).Single(t => t.AssignedUserId == _a);
        _app.User.UserId = _a;
        Assert.True((await _app.Send(new DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null))).IsSuccess);
        Assert.Equal(WorkflowTaskStatus.Pending, (await Tasks()).Single(t => t.AssignedUserId == _b).Status); // vẫn theo quy trình cũ
        Assert.Equal("Draft", (await Doc(id)).Status);
    }

    [Fact]
    public async Task Case10_max_one_level_assigns_only_the_first_step()
    {
        await TwoLevelProcess();
        await Policy("Workflow", 1);
        var id = await Draft();
        await _app.Send(new SubmitDocumentCommand(id));
        var task = Assert.Single(await Tasks());
        Assert.Equal("CAP_1", task.StepCode);
        _app.User.UserId = _a;
        Assert.True((await _app.Send(new DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null))).IsSuccess);
        await _app.RunWorkflowOutboxAsync();
        Assert.Equal("Reviewed", (await Doc(id)).Status);
    }

    [Fact]
    public async Task Case11_global_switch_off_auto_approves_every_type_and_overrides_per_type_settings()
    {
        await TwoLevelProcess();
        await Policy("Workflow");
        _app.Settings.Values[WorkflowSettingKeys.GlobalMode] = "Off";
        var id = await Draft();
        Assert.Equal("Approved", (await _app.Send(new SubmitDocumentCommand(id))).Value.Status);
        Assert.Equal("Reviewed", (await Doc(id)).Status);
        var effective = (await _app.Send(new GetEffectiveWorkflowPolicyQuery("Document"))).Value;
        Assert.False(effective.ApprovalEnabled);
        Assert.True(effective.GlobalOff);
    }

    [Fact]
    public async Task Policy_validation_and_concurrency()
    {
        Assert.Equal(PlatformErrors.ResourceTypeNotSupported("Khong_Co").Code, (await _app.Send(new SaveWorkflowPolicyCommand("Khong_Co", "Off", null, null))).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveWorkflowPolicyCommand("Document", "Workflow", 4, null))).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveWorkflowPolicyCommand("Document", "Tam_Tat", null, null))).Error.Code);
        var row = (await _app.Send(new SaveWorkflowPolicyCommand("Document", "Workflow", 2, null))).Value;
        Assert.Equal("IF_MATCH_REQUIRED", (await _app.Send(new SaveWorkflowPolicyCommand("Document", "Off", null, null))).Error.Code);
        var off = (await _app.Send(new SaveWorkflowPolicyCommand("Document", "Off", 2, Convert.FromBase64String(row.RowVersion!)))).Value;
        Assert.Null(off.MaxLevels); // tắt duyệt thì bỏ số cấp
        var list = (await _app.Send(new ListWorkflowPoliciesQuery())).Value;
        Assert.Equal("Off", Assert.Single(list.Policies).Mode);
    }

    public void Dispose() => _app.Dispose();

    private sealed class NoSecrets : Ems.BuildingBlocks.Application.Settings.ISettingsSecrets
    {
        public bool Available => false;
        public string Protect(string value) => throw new InvalidOperationException("Không có khóa chủ trong test.");
        public string? Unprotect(string protectedValue) => null;
    }
}
