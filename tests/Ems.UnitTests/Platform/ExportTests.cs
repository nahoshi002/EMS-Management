using System.Text;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Application.Exports;
using Ems.Modules.Platform.Application.Imports;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Platform;

/// <summary>FR-SYS-006 "xuất theo quyền", FR-IAM-005 (xuất tệp tuân quyền trường), FR-SYS-007 (nhật ký xuất tệp), NFR-SEC-001.</summary>
public sealed class ExportTests : IDisposable
{
    private readonly TestApp _app = new(configure: s => s.Configure<ExportOptions>(o => o.MaxRows = 5));

    private static Dictionary<string, string?> F(params (string Key, string? Value)[] filters) =>
        filters.ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);

    private async Task<string[]> Export(string type, Dictionary<string, string?>? filters = null)
    {
        var result = await _app.Send(new ExportDataQuery(type, filters ?? []));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return Encoding.UTF8.GetString(result.Value.Content).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    private async Task<Guid> Employee(string code, string? identity = null) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, $"{code}@nah.vn", null, identity, null))).Value.Id;

    [Fact]
    public async Task FR_SYS_006_employee_export_uses_import_template_columns_so_it_can_be_reloaded()
    {
        await Employee("NV01", "001099012345");
        var lines = await Export("Employee");
        var template = Encoding.UTF8.GetString((await _app.Send(new GetImportTemplateQuery("Employee"))).Value).TrimStart('﻿').TrimEnd();

        Assert.Equal(template, lines[0]);
        Assert.Equal("NV01,Nhân viên NV01,,NV01@nah.vn,,001099012345,", lines[1]);
    }

    [Fact]
    public async Task FR_IAM_005_identity_column_follows_field_permission_and_its_own_scope()
    {
        var e1 = await Employee("NV01", "111");
        await Employee("NV02", "222");

        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Identity] = [new PermissionScope(ScopeTypes.AssignedRecord, e1)];
        var scoped = await Export("Employee");
        Assert.EndsWith(",111,", scoped[1]);
        Assert.EndsWith(",,", scoped[2]); // NV02: ngoài phạm vi quyền định danh

        _app.Permissions.Scopes.Remove(HumanResourcePermissions.Employee.Identity);
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Identity);
        var none = await Export("Employee");
        Assert.DoesNotContain("Employee_Identity_Number", none[0]);
        Assert.DoesNotContain(none, l => l.Contains("111") || l.Contains("222"));
    }

    [Fact]
    public async Task NFR_SEC_001_export_follows_list_scope_and_filters()
    {
        var mine = await Employee("NV01");
        await Employee("NV02");
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Read] = [new PermissionScope(ScopeTypes.AssignedRecord, mine)];

        var lines = await Export("Employee");
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("NV01,", lines[1]);

        _app.Permissions.Scopes.Remove(HumanResourcePermissions.Employee.Read);
        Assert.Equal(2, (await Export("Employee", F(("Search", "NV02")))).Length); // tiêu đề + NV02
        Assert.Single(await Export("Employee", F(("Status", "Active")))); // chỉ dòng tiêu đề: hồ sơ mới đều là nháp
    }

    [Fact]
    public async Task Export_requires_read_permission_and_records_denial()
    {
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Read);
        var result = await _app.Send(new ExportDataQuery("Employee", F()));

        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Contains(_app.Denied.Records, r => r.Resource == "Export:Employee");
        Assert.DoesNotContain((await _app.Send(new ListExportTypesQuery())).Value, t => t.Type == "Employee");
    }

    [Theory]
    [InlineData("Status", "KhongCo", "EXPORT_FILTER_INVALID")]
    [InlineData("Department_ID", "abc", "EXPORT_FILTER_INVALID")]
    [InlineData("Luong", "1", "EXPORT_FILTER_INVALID")]
    public async Task Invalid_or_unsupported_filters_are_rejected(string key, string value, string code)
    {
        var result = await _app.Send(new ExportDataQuery("Employee", F((key, value))));
        Assert.Equal(code, result.Error.Code);
    }

    [Fact]
    public async Task Export_over_the_row_limit_asks_to_narrow_filters()
    {
        for (var i = 1; i <= 6; i++) await Employee($"NV0{i}");
        Assert.Equal("EXPORT_TOO_LARGE", (await _app.Send(new ExportDataQuery("Employee", F()))).Error.Code);
        Assert.Equal(2, (await Export("Employee", F(("Search", "NV06")))).Length);
    }

    [Fact]
    public async Task FR_SYS_007_each_export_is_audited_with_filters_and_row_count()
    {
        await Employee("NV01");
        await Export("Employee", F(("Search", "NV")));
        var audit = await _app.Sys(db => db.AuditLogs.SingleAsync(a => a.Action == "Export"));

        Assert.Equal("Export:Employee", audit.ResourceType);
        Assert.Contains("\"rows\":1", audit.BeforeAfter);
        Assert.Contains("NV", audit.BeforeAfter);
    }

    [Fact]
    public async Task Department_and_position_exports_use_workbook_columns()
    {
        var parent = (await _app.Send(new CreateDepartmentCommand("A", "Khối A", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", parent);
        var child = (await _app.Send(new CreateDepartmentCommand("A1", "Khoa A1", null, parent, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", child);
        await _app.Send(new CreatePositionCommand(child, "P1", "Điều dưỡng", 3, "Chăm sóc"));

        var departments = await Export("Department");
        Assert.StartsWith("Department_Code,Department_Name,Parent_Department_Code", departments[0]);
        Assert.StartsWith("A1,Khoa A1,A,2020-01-01", departments[2]);

        var positions = await Export("Position", F(("Department_ID", child.ToString())));
        Assert.Equal("P1,Điều dưỡng,A1,3,Chăm sóc,Active", positions[1]);
    }

    [Fact]
    public async Task FR_DOC_007_document_export_does_not_reveal_titles_outside_scope()
    {
        await _app.Send(new CreateDocumentCommand("QT-MAT", "Tài liệu mật của người khác", "Quy_Trinh", "Han_Che"));
        _app.User.UserId = Guid.NewGuid(); // người xuất là người khác, chỉ có phạm vi Self
        await _app.Send(new CreateDocumentCommand("QT-CUA-TOI", "Quy trình của tôi", "Quy_Trinh", "Noi_Bo"));
        _app.Permissions.Scopes[DocumentPermissions.Read] = [new PermissionScope(ScopeTypes.Self, null)];

        var lines = await Export("Document");
        Assert.Equal(2, lines.Length);
        Assert.DoesNotContain(lines, l => l.Contains("Tài liệu mật"));
        Assert.StartsWith("QT-CUA-TOI,", lines[1]);
    }

    // ADR-0011: tệp xuất áp cùng điều kiện lọc theo cột (tham số Filter) như màn danh sách.
    private async Task<Result<ExportFile>> ExportFiltered(string type, params string[] columnFilters) =>
        await _app.Send(new ExportDataQuery(type, F(), ExportFormat.Csv, columnFilters));

    private static string[] Lines(ExportFile file) =>
        Encoding.UTF8.GetString(file.Content).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task ADR_0011_custom_export_applies_column_filters_like_the_list()
    {
        await Employee("NV01");
        await Employee("NV02");
        await Employee("KT03");

        var lines = Lines((await ExportFiltered("Employee", "code~NV")).Value);
        Assert.Equal(3, lines.Length); // tiêu đề + NV01, NV02
        Assert.DoesNotContain(lines, l => l.StartsWith("KT03,"));

        var exact = Lines((await ExportFiltered("Employee", "code~NV", "name~NV02")).Value);
        Assert.Equal(2, exact.Length);
        Assert.StartsWith("NV02,", exact[1]);
    }

    [Fact]
    public async Task ADR_0011_list_based_export_passes_column_filters_to_the_list_query()
    {
        await _app.Send(new Ems.Modules.Organization.Application.Branches.CreateBranchCommand("CN1", "Chi nhánh Một", null));
        await _app.Send(new Ems.Modules.Organization.Application.Branches.CreateBranchCommand("CN2", "Chi nhánh Hai", null));

        var lines = Lines((await ExportFiltered("Branch", "name~Hai")).Value);
        Assert.Equal(2, lines.Length);
        Assert.Contains("CN2", lines[1]);
    }

    [Fact]
    public async Task ADR_0011_unknown_column_is_rejected_like_the_list()
    {
        await Employee("NV01");
        Assert.Equal("INVALID_FILTER_FIELD", (await ExportFiltered("Employee", "identityNumber~001")).Error.Code);
        Assert.Equal("INVALID_FILTER_FIELD", (await ExportFiltered("Branch", "address~x")).Error.Code);
    }

    [Fact]
    public async Task ADR_0011_export_without_column_filter_support_refuses_instead_of_ignoring()
    {
        var result = await ExportFiltered("Equipment_Requirement", "code~x");
        Assert.Equal("EXPORT_FILTER_INVALID", result.Error.Code);
    }

    public void Dispose() => _app.Dispose();
}
