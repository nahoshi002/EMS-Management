using System.Text;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Reports;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Organization.Contracts;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Reports;

/// <summary>
/// API-ORG-06 (FR-ORG-004, FR-ORG-008) và API-HR-06 trên một tổ chức mẫu, hôm nay = 10/11/2026:
/// <code>
/// A (có phụ trách) ── C (con của A)      B (thiếu phụ trách)
///   P1 định biên 2                         P2 định biên 1
/// E1: chính A/P1   E2: chính A/P1 + kiêm nhiệm B/P2   E3: chính B/P2
/// E4: hồ sơ nháp có phân công A/P1 (không đếm)       E5: đã phát hành, phân công chính kết thúc 01/10/2026
/// </code>
/// </summary>
public sealed class ReportTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _a, _b, _c, _p1, _p2;
    private Guid _e1, _e2, _e3, _e4, _e5;

    private static readonly DateOnly Start = new(2026, 1, 1);

    private async Task<Guid> Department(string code, Guid? parent, Guid? manager)
    {
        var id = (await _app.Send(new CreateDepartmentCommand(code, $"Đơn vị {code}", null, parent, new DateOnly(2020, 1, 1), null, manager))).Value.Id;
        await _app.ApproveAsync("Department", id);
        return id;
    }

    private async Task<Guid> Employee(string code) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;

    private Task<Result<EmployeeAssignmentDto>> Assign(Guid employee, Guid position, Guid department, bool primary, DateOnly from, DateOnly? to = null) =>
        _app.Send(new CreateAssignmentCommand(employee, position, department, primary, from, to));

    private async Task SeedAsync()
    {
        var manager = await Employee("TK");
        _a = await Department("A", null, manager);
        _b = await Department("B", null, null);
        _c = await Department("C", _a, manager);
        (await _app.Send(new CreateDepartmentCommand("NHAP", "Phương án chưa duyệt", null, null, new DateOnly(2020, 1, 1), null, null))).Value.ToString();
        _p1 = (await _app.Send(new CreatePositionCommand(_a, "P1", "Điều dưỡng", 2, null))).Value.Id;
        _p2 = (await _app.Send(new CreatePositionCommand(_b, "P2", "Bác sĩ", 1, null))).Value.Id;

        _e1 = await Employee("E1"); await Assign(_e1, _p1, _a, true, Start);
        _e2 = await Employee("E2"); await Assign(_e2, _p1, _a, true, Start); await Assign(_e2, _p2, _b, false, Start);
        _e3 = await Employee("E3"); await Assign(_e3, _p2, _b, true, Start);
        _e5 = await Employee("E5"); await Assign(_e5, _p2, _b, true, Start, new DateOnly(2026, 10, 1));
        foreach (var e in new[] { _e1, _e2, _e3 }) await _app.ApproveAsync("Employee", e);
        _app.Clock.Now = new DateTimeOffset(2026, 9, 1, 3, 0, 0, TimeSpan.Zero); // E5 được duyệt khi còn phân công
        await _app.ApproveAsync("Employee", _e5);
        _app.Clock.Now = new DateTimeOffset(2026, 11, 10, 3, 0, 0, TimeSpan.Zero);
        _e4 = await Employee("E4"); await Assign(_e4, _p1, _a, true, Start); // nháp
    }

    private async Task<OrganizationReportDto> OrgReport(Guid? department = null, DateOnly? on = null, bool export = false) =>
        (await _app.Send(new GetOrganizationReportQuery(on, department, export))).Value;

    // ---------- API-ORG-06 ----------

    [Fact]
    public async Task FR_ORG_008_people_and_positions_are_counted_separately_and_compared_to_headcount()
    {
        await SeedAsync();
        var report = await OrgReport();

        var a = report.Departments.Single(d => d.Code == "A");
        var b = report.Departments.Single(d => d.Code == "B");
        Assert.True(report.PeopleInScope);
        Assert.Equal((2, 0), (a.PrimaryPeople!.Value, a.ConcurrentPeople!.Value)); // E4 nháp không đếm
        Assert.Equal((1, 1), (b.PrimaryPeople!.Value, b.ConcurrentPeople!.Value)); // E2 kiêm nhiệm tách riêng, E5 đã hết phân công

        // FR-ORG-004: định biên so với người đang giữ tại cùng ngày.
        var p1 = Assert.Single(a.Positions);
        var p2 = Assert.Single(b.Positions);
        Assert.Equal((2, 2, 0), (p1.Headcount, p1.Holders!.Value, p1.Gap!.Value));
        Assert.Equal((1, 2, 1), (p2.Headcount, p2.Holders!.Value, p2.Gap!.Value));

        // Số người (mỗi người một lần) khác số vị trí đang được giữ.
        Assert.Equal(3, report.Totals.DistinctPeople);
        Assert.Equal(3, report.Totals.PrimaryAssignments);
        Assert.Equal(1, report.Totals.ConcurrentAssignments);

        Assert.False(a.MissingManager);
        Assert.True(b.MissingManager);
        Assert.Equal(1, report.Totals.DepartmentsMissingManager);
        Assert.Equal(1, report.Departments.Single(d => d.Code == "C").Level);
    }

    [Fact]
    public async Task Draft_plans_are_excluded_and_past_dates_show_the_structure_at_that_time()
    {
        await SeedAsync();
        Assert.DoesNotContain((await OrgReport()).Departments, d => d.Code == "NHAP");

        var past = await OrgReport(on: new DateOnly(2026, 9, 15));
        Assert.Equal(2, past.Departments.Single(d => d.Code == "B").PrimaryPeople); // E5 còn công tác ngày 15/09/2026
        Assert.Empty((await OrgReport(on: new DateOnly(2019, 12, 31))).Departments);
    }

    [Fact]
    public async Task FR_ORG_008_filter_by_unit_includes_its_subtree_and_recounts_people()
    {
        await SeedAsync();
        var report = await OrgReport(department: _a);

        Assert.Equal(new[] { "A", "C" }, report.Departments.Select(d => d.Code));
        Assert.Equal(2, report.Totals.DistinctPeople);
        Assert.Equal(0, report.Totals.ConcurrentAssignments); // kiêm nhiệm của E2 ở B nằm ngoài cây con
    }

    [Fact]
    public async Task FR_SYS_008_without_hr_permission_report_has_structure_only()
    {
        await SeedAsync();
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Read);
        var report = await OrgReport();

        Assert.False(report.PeopleInScope);
        Assert.All(report.Departments, d => Assert.Null(d.PrimaryPeople));
        Assert.Null(report.Totals.DistinctPeople);
        Assert.Equal(3, report.Totals.PlannedHeadcount);
        Assert.Null(report.Departments.Single(d => d.Code == "A").Positions[0].Holders);
    }

    [Fact]
    public async Task FR_SYS_008_counts_only_employees_in_viewer_scope()
    {
        await SeedAsync();
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Read] = [new PermissionScope(ScopeTypes.Department, _a)];
        var report = await OrgReport();

        var b = report.Departments.Single(d => d.Code == "B");
        Assert.Equal(0, b.PrimaryPeople);    // E3 ngoài phạm vi
        Assert.Equal(1, b.ConcurrentPeople); // E2 trong phạm vi (công tác tại A)
        Assert.Equal(2, report.Totals.DistinctPeople);
    }

    [Fact]
    public async Task FR_SYS_007_export_is_audited_and_csv_has_one_row_per_position()
    {
        await SeedAsync();
        var report = await OrgReport(export: true);
        var csv = Encoding.UTF8.GetString(OrganizationReportCsv.Write(report)).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(1 + 3, csv.Length); // tiêu đề + A/P1 + B/P2 + C (chưa có vị trí)
        Assert.Equal(1, await _app.Org(db => db.AuditLogs.CountAsync(l => l.ResourceType == "Department_Report" && l.Action == "Export")));
    }

    // ---------- API-HR-06 ----------

    private async Task<HumanResourceReportDto> HrReport(DateOnly? from = null, DateOnly? to = null) =>
        (await _app.Send(new GetHumanResourceReportQuery(from, to, null, null, false))).Value;

    [Fact]
    public async Task HR_06_structure_and_incomplete_profiles()
    {
        await SeedAsync();
        var report = await HrReport();

        Assert.Equal(new DateOnly(2026, 11, 1), report.From); // mặc định tháng của ngày tham chiếu
        Assert.Equal(3, report.Totals.DistinctPeople);
        Assert.Equal(2, report.Departments.Single(d => d.Code == "A").PrimaryPeople);

        var incomplete = report.IncompleteProfiles.ToDictionary(p => p.Code);
        Assert.Contains("FR-HR-001", incomplete["E4"].Reasons[0]);                // nháp
        Assert.Contains("phân công chính", incomplete["E5"].Reasons[0]);          // đang hoạt động, hết phân công
        Assert.Contains("TK", incomplete.Keys);                                   // người phụ trách còn là hồ sơ nháp
        Assert.DoesNotContain("E1", incomplete.Keys);
    }

    [Fact]
    public async Task FR_HR_004_transfer_is_reported_once_as_out_and_in()
    {
        await SeedAsync();
        var current = (await _app.Send(new ListAssignmentsQuery(_e1, null))).Value.Single();
        await _app.Send(new EndAssignmentCommand(_e1, current.Id, Convert.FromBase64String(current.RowVersion), new DateOnly(2026, 11, 5)));
        await Assign(_e1, _p2, _b, true, new DateOnly(2026, 11, 5));

        var report = await HrReport(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 1));
        var a = report.Departments.Single(d => d.Code == "A");
        var b = report.Departments.Single(d => d.Code == "B");

        Assert.Equal((1, 0), (a.TransfersOut, a.PrimaryEnded));
        Assert.Equal((1, 0), (b.TransfersIn, b.NewPrimary));
        Assert.Equal(2, b.PrimaryPeople);

        var october = await HrReport(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1));
        Assert.Equal(1, october.Departments.Single(d => d.Code == "B").PrimaryEnded); // E5 kết thúc 01/10
    }

    [Fact]
    public async Task FR_SYS_008_hr_report_follows_viewer_scope_and_requires_permission()
    {
        await SeedAsync();
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Read] = [new PermissionScope(ScopeTypes.AssignedRecord, _e1)];
        var report = await HrReport();
        Assert.Equal(1, report.Totals.DistinctPeople);
        Assert.Empty(report.IncompleteProfiles);

        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Report);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetHumanResourceReportQuery(null, null, null, null, false))).Error.Type);
    }

    [Fact]
    public async Task HR_06_period_must_be_complete_and_ordered()
    {
        var onlyFrom = await _app.Send(new GetHumanResourceReportQuery(new DateOnly(2026, 1, 1), null, null, null, false));
        var reversed = await _app.Send(new GetHumanResourceReportQuery(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1), null, null, false));
        Assert.Equal(ErrorType.Validation, onlyFrom.Error.Type);
        Assert.Equal(ErrorType.Validation, reversed.Error.Type);
    }

    public void Dispose() => _app.Dispose();
}
