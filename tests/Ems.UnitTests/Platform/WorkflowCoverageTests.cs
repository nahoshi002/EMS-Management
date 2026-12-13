using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Platform;

/// <summary>FR-SYS-002: màn Quy trình duyệt báo loại hồ sơ chưa có quy trình đang hiệu lực (trình sẽ lỗi WORKFLOW_NO_ACTIVE_VERSION).</summary>
public sealed class WorkflowCoverageTests : IDisposable
{
    private readonly TestApp _app = new();

    public void Dispose() => _app.Dispose();

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task<WorkflowCoverageDto> Coverage(string type) =>
        Assert.Single((await _app.Send(new ListWorkflowCoverageQuery())).Value, c => c.ResourceType == type);

    [Fact]
    public async Task FR_SYS_002_type_without_definition_is_reported_missing()
    {
        var all = (await _app.Send(new ListWorkflowCoverageQuery())).Value;
        Assert.Contains(all, c => c.ResourceType == "Organization_Change_Plan");
        Assert.All(all, c => Assert.False(c.HasActiveVersion));
        Assert.Equal(all.Select(c => c.ResourceType).Order(StringComparer.Ordinal), all.Select(c => c.ResourceType));
    }

    [Fact]
    public async Task FR_SYS_002_only_active_definition_with_active_effective_version_counts()
    {
        var approver = await _app.Sec(async db =>
        {
            var user = User.Create(_app.User.CompanyId, "duyetocp", UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{approver}}"] } } ] }""";
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT-OCP", "Phương án cơ cấu", "Organization_Change_Plan"))).Value;
        var draft = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now.AddDays(-1)))).Value;
        Assert.False((await Coverage("Organization_Change_Plan")).HasActiveVersion); // chỉ có bản nháp

        var future = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now.AddDays(5)))).Value;
        await _app.Send(new ActivateWorkflowVersionCommand(future.Id, V(future.RowVersion)));
        Assert.False((await Coverage("Organization_Change_Plan")).HasActiveVersion); // chưa tới ngày hiệu lực

        await _app.Send(new ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        Assert.True((await Coverage("Organization_Change_Plan")).HasActiveVersion);

        var current = Assert.Single((await _app.Send(new ListWorkflowDefinitionsQuery("Organization_Change_Plan"))).Value);
        await _app.Send(new ChangeWorkflowDefinitionStatusCommand(current.Id, V(current.RowVersion), Ems.Modules.Platform.Domain.WorkflowDefinitionStatus.Inactive));
        Assert.False((await Coverage("Organization_Change_Plan")).HasActiveVersion); // quy trình ngừng dùng
    }

    [Fact]
    public async Task FR_SYS_002_home_widget_counts_missing_types_for_workflow_managers_only()
    {
        var all = (await _app.Send(new ListWorkflowCoverageQuery())).Value;
        var widget = Assert.Single((await _app.Send(new GetMyDashboardQuery())).Value.Widgets, w => w.Key == "SYS.Workflow_Missing");
        Assert.Equal((all.Count(c => !c.HasActiveVersion), "Warning", "/sys/workflows"), ((int)widget.Value!.Value, widget.Severity, widget.Link));

        _app.Permissions.AllowAll = false;
        _app.Permissions.Granted.Add(PlatformPermissions.Definition.Read); // xem được quy trình nhưng không sửa được → không hiện ô
        Assert.DoesNotContain((await _app.Send(new GetMyDashboardQuery())).Value.Widgets, w => w.Key == "SYS.Workflow_Missing");
    }
}
