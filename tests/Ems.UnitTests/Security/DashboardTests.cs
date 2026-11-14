using Ems.Modules.HumanResource.Application.Credentials;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Application.Users;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Security;

/// <summary>
/// Trang tổng quan (chốt 2026-11-14): ô hiện tự động theo quyền; mỗi phân hệ tự tính trong phạm vi; một phân hệ lỗi không làm hỏng trang. Chứng chỉ hết hạn /
/// sắp hết hạn tính theo bản hiệu lực xa nhất của mỗi người × loại (đã gia hạn thì bản cũ không còn tính).
/// </summary>
public sealed class DashboardTests : IDisposable
{
    private readonly TestApp _app = new();

    [Fact]
    public async Task Full_permission_user_gets_widgets_from_every_module_without_failures()
    {
        var dashboard = (await _app.Send(new GetMyDashboardQuery())).Value;
        Assert.Empty(dashboard.FailedModules);
        var keys = dashboard.Widgets.Select(w => w.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        foreach (var expected in new[]
                 {
                     "SYS.My_Pending_Tasks", "EML.My_Unread_Notifications", "IAM.Users_Locked", "HR.Headcount", "CER.Credentials_Expiring", "TIME.Understaffed_Week",
                     "TIME.Clocks_Offline", "PAY.Periods_In_Progress", "TRN.Courses_Upcoming", "AST.Equipment_Not_Operational", "EQC.Certificates_Expired",
                     "INV.Stock_Alerts", "PUR.Orders_Awaiting_Receipt", "FIN.Requests_Unpaid", "FIN.Debts_Overdue", "CRM.Care_Tasks_Due", "CRM.Satisfaction_30d",
                     "CASE.Open", "CASE.Sla_Overdue", "RSK.Actions_Overdue", "PRJ.Projects_Active", "DOC.Documents_Unpublished",
                 })
            Assert.Contains(expected, keys);
        Assert.All(dashboard.Widgets, w => Assert.Contains(w.Severity, new[] { "Info", "Ok", "Warning", "Danger" }));
    }

    [Fact]
    public async Task User_without_permissions_only_sees_own_notifications()
    {
        _app.Permissions.AllowAll = false;
        var dashboard = (await _app.Send(new GetMyDashboardQuery())).Value;
        Assert.Equal(["EML.My_Unread_Notifications"], dashboard.Widgets.Select(w => w.Key).ToList());
    }

    [Fact]
    public async Task Credential_expiry_counts_only_the_latest_validity_per_employee_and_type()
    {
        var today = DateOnly.FromDateTime(_app.Clock.Now.UtcDateTime);
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Trần Thị B", null, null, null, null, null))).Value.Id;
        var unit = (await _app.Send(new CreateDepartmentCommand("KCC", "Khoa Cấp cứu", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var nurse = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(employee, nurse, unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", employee);
        var renewed = (await _app.Send(new CreateCredentialTypeCommand("CCHN", "Chứng chỉ hành nghề", false))).Value.Id;
        var soon = (await _app.Send(new CreateCredentialTypeCommand("BLS", "Hồi sinh tim phổi", false))).Value.Id;
        var lapsed = (await _app.Send(new CreateCredentialTypeCommand("ACLS", "Hồi sinh nâng cao", false))).Value.Id;
        async Task Add(Guid type, DateOnly from, DateOnly to) =>
            Assert.True((await _app.Send(new CreateCredentialCommand(employee, type, $"SO-{Guid.NewGuid():N}"[..12], "Sở Y tế", from, to, false, null))).IsSuccess);
        await Add(renewed, today.AddDays(-400), today.AddDays(-10)); // hết hạn nhưng đã có bản mới
        await Add(renewed, today.AddDays(-9), today.AddDays(300));
        await Add(soon, today.AddDays(-100), today.AddDays(10));
        await Add(lapsed, today.AddDays(-400), today.AddDays(-1));

        var widgets = (await _app.Send(new GetMyDashboardQuery())).Value.Widgets.ToDictionary(w => w.Key);
        Assert.Equal((1m, "Danger"), (widgets["CER.Credentials_Expired"].Value!.Value, widgets["CER.Credentials_Expired"].Severity));
        Assert.Equal((1m, "Warning"), (widgets["CER.Credentials_Expiring"].Value!.Value, widgets["CER.Credentials_Expiring"].Severity));
        Assert.Equal(1m, widgets["HR.Headcount"].Value);
    }

    public void Dispose() => _app.Dispose();
}
