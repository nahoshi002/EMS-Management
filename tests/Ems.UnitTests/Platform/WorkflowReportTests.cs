using System.Text;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Instances;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Platform;

/// <summary>API-SYS-06, FR-SYS-008: tổng hợp theo loại, trạng thái, kỳ, đơn vị người trình; hàng chờ; chỉ dữ liệu trong quyền.</summary>
public sealed class WorkflowReportTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _approver, _unit;

    private Task<Guid> NewUser(string login, Guid? employee = null) => _app.Sec(async db =>
    {
        var user = User.Create(_app.User.CompanyId, login, employee is null ? UserType.Service : UserType.Employee, employee, null);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    });

    /// <summary>Người trình là nhân viên công tác chính tại Khoa Nội; quy trình Document một bước do _approver duyệt.</summary>
    private async Task SeedAsync()
    {
        _unit = (await _app.Send(new CreateDepartmentCommand("KN", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        var position = (await _app.Send(new CreatePositionCommand(_unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(employee, position, _unit, true, new DateOnly(2025, 1, 1), null));

        _author = await NewUser("author", employee);
        _approver = await NewUser("approver");
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT", "Duyệt văn bản", "Document"))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
        var version = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now.AddDays(-30)))).Value;
        await _app.Send(new ActivateWorkflowVersionCommand(version.Id, Convert.FromBase64String(version.RowVersion)));
    }

    private async Task<WorkflowInstanceDto> SubmitDocument(string code, Guid? user = null)
    {
        _app.User.UserId = user ?? _author;
        var document = (await _app.Send(new CreateDocumentCommand(code, code, "Quy_Trinh", "Noi_Bo"))).Value.Id;
        await _app.Send(new UploadDocumentVersionCommand(document, "a.pdf", new MemoryStream(Encoding.UTF8.GetBytes("%PDF- " + code)), null, null));
        return (await _app.Send(new SubmitDocumentCommand(document))).Value;
    }

    private async Task Decide(Guid instance, WorkflowTaskDecision decision)
    {
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instance));
        _app.User.UserId = _approver;
        await _app.Send(new DecideWorkflowTaskCommand(task.Id, decision, decision == WorkflowTaskDecision.Approved ? null : "Lý do"));
    }

    private async Task<WorkflowReportDto> Report(DateOnly? from = null, DateOnly? to = null) =>
        (await _app.Send(new GetWorkflowReportQuery(from, to, null, false))).Value;

    [Fact]
    public async Task FR_SYS_008_summary_by_status_duration_unit_and_queue()
    {
        await SeedAsync();
        var approved = await SubmitDocument("VB1");
        var rejected = await SubmitDocument("VB2");
        await SubmitDocument("VB3"); // còn chờ duyệt
        _app.Clock.Now = _app.Clock.Now.AddHours(6);
        await Decide(approved.Id, WorkflowTaskDecision.Approved);
        await Decide(rejected.Id, WorkflowTaskDecision.Rejected);
        _app.Clock.Now = _app.Clock.Now.AddDays(2);

        var report = await Report();

        Assert.Equal(3, report.Total);
        Assert.Equal(new[] { ("Approved", 1), ("In_Review", 1), ("Rejected", 1) },
            report.Statuses.Select(s => (s.Status, s.Count)).OrderBy(s => s.Status));
        var duration = Assert.Single(report.Durations);
        Assert.Equal((2, 6.0), (duration.Completed, duration.AverageHours));

        var unit = Assert.Single(report.Units);
        Assert.Equal(("KN", 3, 1, 1, 1), (unit.DepartmentCode, unit.Total, unit.Running, unit.Approved, unit.RejectedOrReturned));

        var queue = Assert.Single(report.Queue);
        Assert.Equal((_approver, 1, 2), (queue.AssignedUserId, queue.Pending, queue.OldestPendingDays));
    }

    [Fact]
    public async Task Submitter_without_employee_link_is_reported_under_unknown_unit_and_held_processes_are_listed()
    {
        await SeedAsync();
        var serviceUser = await NewUser("service");
        await SubmitDocument("VB1", serviceUser);

        // Quy trình thứ hai giữ chờ: người duyệt duy nhất bị khóa.
        await _app.Sec(async db => { (await db.Users.SingleAsync(u => u.Id == _approver)).Lock("Nghỉ phép", _app.Clock.Now); return await db.SaveChangesAsync(); });
        var held = await SubmitDocument("VB2");

        var report = await Report();
        Assert.Contains(report.Units, u => u.DepartmentId is null && u.Total == 1);
        Assert.Equal(held.Id, Assert.Single(report.HeldForApprovers));
    }

    [Fact]
    public async Task Period_is_by_local_creation_date_and_drill_down_returns_the_same_instances()
    {
        await SeedAsync();
        _app.Clock.Now = new DateTimeOffset(2026, 10, 31, 17, 30, 0, TimeSpan.Zero); // 17:30 UTC 31/10 = 00:30 01/11 giờ Việt Nam
        await SubmitDocument("VB-THANG-11");
        _app.Clock.Now = new DateTimeOffset(2026, 10, 31, 16, 30, 0, TimeSpan.Zero); // 23:30 31/10 giờ Việt Nam
        await SubmitDocument("VB-THANG-10");

        var november = await Report(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 1));
        Assert.Equal(1, november.Total);

        _app.User.UserId = _author;
        var drill = await _app.Send(new ListWorkflowInstancesQuery(new PageRequest(), null, null, null, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 1)));
        Assert.Equal(november.Total, drill.Value.TotalCount);
    }

    [Fact]
    public async Task FR_SYS_008_totals_only_include_processes_in_viewer_scope()
    {
        await SeedAsync();
        await SubmitDocument("VB1");
        var other = await NewUser("other");
        await SubmitDocument("VB2", other);

        _app.Permissions.Scopes[PlatformPermissions.Instance.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = other;
        var report = await Report();

        Assert.Equal(1, report.Total);
        Assert.Equal(1, Assert.Single(report.Queue).Pending); // chỉ việc chờ của quy trình mình trình, không gồm của người khác
    }

    [Fact]
    public async Task Csv_sections_and_export_audit()
    {
        await SeedAsync();
        await SubmitDocument("VB1");
        var report = (await _app.Send(new GetWorkflowReportQuery(null, null, null, true))).Value;

        Assert.StartsWith("Ky,Resource_Type,Workflow_Instance_Status,So_Luong",
            Encoding.UTF8.GetString(WorkflowReportCsv.Write(report, null)).TrimStart('﻿'));
        Assert.StartsWith("Resource_Type,Step_Code,Assigned_User_ID",
            Encoding.UTF8.GetString(WorkflowReportCsv.Write(report, "Queue")).TrimStart('﻿'));
        Assert.Equal(1, await _app.Sys(db => db.AuditLogs.CountAsync(a => a.ResourceType == "Workflow_Report" && a.Action == "Export")));

        Assert.Equal(ErrorType.Validation, (await _app.Send(new GetWorkflowReportQuery(new DateOnly(2026, 1, 1), null, null, false))).Error.Type);
    }

    public void Dispose() => _app.Dispose();
}
