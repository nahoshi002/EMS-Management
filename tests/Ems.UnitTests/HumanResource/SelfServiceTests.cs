using System.Text;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// FR-HR-008 tự phục vụ, UAT-024 (chốt 2026-11-13): nhân viên xem hồ sơ của mình, đề nghị sửa thông tin cá nhân; hồ sơ gốc chỉ đổi sau duyệt SYS,
/// lưu giá trị cũ và chứng từ (bắt buộc khi sửa giấy tờ). Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.
/// </summary>
public sealed class SelfServiceTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _hr, _approver, _employee, _employeeUser, _other;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private static readonly Dictionary<string, string?> PhoneOnly = new() { ["Phone"] = "0909 000 111" };

    private async Task SeedAsync()
    {
        _hr = _app.User.UserId;
        var unit = (await _app.Send(new CreateDepartmentCommand("KKB", "Khoa Khám bệnh", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn Văn A", new DateOnly(1990, 1, 2), "a@nah.vn", "0901234567", "001090000001",
            null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_employee, position, unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", _employee);
        _employeeUser = (await _app.Send(new CreateUserCommand("nv01", "Employee", _employee, null))).Value.Id;
        _other = (await _app.Send(new CreateUserCommand("khac01", "Employee", null, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-ss", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand("QT-SS", "Duyệt sửa thông tin",
            "Employee_Change_Request"))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
        var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
            _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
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

    [Fact]
    public async Task UAT024_original_changes_only_after_approval_and_keeps_old_values_and_evidence()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var profile = (await _app.Send(new GetMyProfileQuery())).Value;
        Assert.Equal(("NV01", "001090000001"), (profile.Employee.Code, profile.Employee.IdentityNumber)); // thấy CCCD của chính mình

        // Trường không được tự sửa, không thay đổi gì → từ chối.
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateMyChangeRequestCommand(new Dictionary<string, string?> { ["HireDate"] = "2020-01-01" },
            "x"))).Error.Type);
        Assert.Equal("changes", (await _app.Send(new CreateMyChangeRequestCommand(new Dictionary<string, string?> { ["Phone"] = "0901234567" }, "x")))
            .Error.FieldErrors!.Keys.Single());

        var changes = new Dictionary<string, string?> { ["Name"] = "Nguyễn Văn Anh", ["Phone"] = "0909 000 111", ["IdentityNumber"] = "001090000009" };
        var request = (await _app.Send(new CreateMyChangeRequestCommand(changes, "Đổi tên theo giấy khai sinh, đổi số điện thoại"))).Value;
        Assert.Equal([("IdentityNumber", "001090000001", "001090000009"), ("Name", "Nguyễn Văn A", "Nguyễn Văn Anh"), ("Phone", "0901234567", "0909 000 111")],
            request.Items.Select(i => (i.Field, i.OldValue, i.NewValue)));
        Assert.True(request.NeedsEvidence);
        Assert.Equal("HR_CHANGE_REQUEST_OPEN", (await _app.Send(new CreateMyChangeRequestCommand(PhoneOnly, "x"))).Error.Code);

        // UAT-024: sửa giấy tờ cần chứng từ; hệ thống thay mặt tạo văn bản DOC liên kết với đề nghị.
        Assert.Equal("HR_CHANGE_REQUEST_EVIDENCE_REQUIRED", (await _app.Send(new SubmitMyChangeRequestCommand(request.Request.Id))).Error.Code);
        var attached = await _app.Send(new AttachChangeRequestEvidenceCommand(request.Request.Id, "khai-sinh.pdf",
            new MemoryStream(Encoding.UTF8.GetBytes("%PDF- giay khai sinh"))));
        Assert.True(attached.IsSuccess, attached.IsFailure ? attached.Error.Code + " " + attached.Error.Message + " " + string.Join(";", (attached.Error.FieldErrors ?? new Dictionary<string, string[]>()).Select(kv => kv.Key + "=" + string.Join(",", kv.Value))) : null);
        var withEvidence = attached.Value;
        Assert.Equal("khai-sinh.pdf", withEvidence.EvidenceFileName);
        Assert.Equal("%PDF- giay khai sinh", Encoding.UTF8.GetString((await _app.Send(new GetChangeRequestEvidenceQuery(request.Request.Id))).Value.Content));
        var submitted = (await _app.Send(new SubmitMyChangeRequestCommand(request.Request.Id))).Value;

        // Chưa duyệt: hồ sơ gốc giữ nguyên; người khác không thao tác được đề nghị.
        Assert.Equal("Nguyễn Văn A", (await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee))).Name);
        _app.User.UserId = _other;
        Assert.Equal("HR_NOT_OWN_REQUEST", (await _app.Send(new SubmitMyChangeRequestCommand(request.Request.Id))).Error.Code);
        Assert.Equal("HR_NO_LINKED_EMPLOYEE", (await _app.Send(new GetMyProfileQuery())).Error.Code);

        // Nhân sự không có quyền CCCD: thấy đề nghị nhưng số CCCD bị che.
        _app.User.UserId = _hr;
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Identity);
        var masked = Assert.Single((await _app.Send(new ListChangeRequestsQuery(_employee, null))).Value);
        Assert.Equal(("••••••", "••••••"), (masked.Items[0].OldValue, masked.Items[0].NewValue));
        _app.Permissions.Denied.Clear();

        await Approve(submitted.Id);
        var employee = await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee));
        Assert.Equal(("Nguyễn Văn Anh", "0909000111", "001090000009"), (employee.Name, employee.Phone, employee.IdentityNumber));
        var approved = (await _app.Send(new GetChangeRequestQuery(request.Request.Id))).Value;
        Assert.Equal("Approved", approved.Request.Status);
        Assert.Contains(approved.Items, i => i.Field == "Name" && i.OldValue == "Nguyễn Văn A"); // lưu giá trị cũ
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(l => l.ResourceType == "Employee" && l.Action == "Self_Service_Change")));
    }

    [Fact]
    public async Task Contact_change_needs_only_reason_and_draft_can_be_edited_or_cancelled()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var request = (await _app.Send(new CreateMyChangeRequestCommand(PhoneOnly, "Đổi số"))).Value;
        Assert.False(request.NeedsEvidence);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new UpdateMyChangeRequestCommand(request.Request.Id, V(request.RowVersion),
            new Dictionary<string, string?> { ["Email"] = "khong-hop-le" }, "x"))).Error.Type);
        var edited = (await _app.Send(new UpdateMyChangeRequestCommand(request.Request.Id, V(request.RowVersion),
            new Dictionary<string, string?> { ["Email"] = "anh@nah.vn" }, "Đổi email"))).Value;
        Assert.Equal("Email", Assert.Single(edited.Items).Field);
        var cancelled = (await _app.Send(new CancelMyChangeRequestCommand(request.Request.Id, V(edited.RowVersion)))).Value;
        Assert.Equal("Cancelled", cancelled.Request.Status);

        // Không cần chứng từ: trình thẳng, duyệt xong mới đổi email.
        var second = (await _app.Send(new CreateMyChangeRequestCommand(new Dictionary<string, string?> { ["Email"] = "anh@nah.vn" }, "Đổi email"))).Value;
        var submitted = (await _app.Send(new SubmitMyChangeRequestCommand(second.Request.Id))).Value;
        Assert.Equal("a@nah.vn", (await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee))).Email);
        _app.User.UserId = _hr;
        await Approve(submitted.Id);
        Assert.Equal("anh@nah.vn", (await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee))).Email);
        _app.User.UserId = _employeeUser;
        Assert.Equal(2, (await _app.Send(new GetMyProfileQuery())).Value.ChangeRequests.Count);
    }

    public void Dispose() => _app.Dispose();
}
