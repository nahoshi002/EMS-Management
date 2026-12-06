using Ems.BuildingBlocks.Application.DataCorrection;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Infrastructure.Persistence;
using Ems.Modules.Payroll.Infrastructure.Persistence;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Override;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.Modules.Security.Infrastructure.Persistence;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Công cụ quản trị vượt quyền 3 mức (chốt 2026-11-28, ADR-0009): mức trên gồm mức dưới, lý do bắt buộc, nhật ký Admin_Override.*,
/// che dữ liệu nhạy cảm, bảng chỉ thêm chỉ xem, tự bảo vệ, khóa ngoại phải tồn tại, Row_Version chống ghi đè, không có xóa.
/// </summary>
public sealed class AdminOverrideTests : IDisposable
{
    private readonly TestApp _app = new(configure: s =>
    {
        s.AddDataCorrection<OrganizationDbContext>();
        s.AddDataCorrection<SecurityDbContext>();
        s.AddDataCorrection<HumanResourceDbContext>();
        s.AddDataCorrection<PlatformDbContext>();
        s.AddDataCorrection<PayrollDbContext>();
    });

    private void Level(params string[] permissions)
    {
        _app.Permissions.AllowAll = false;
        _app.Permissions.Granted.Clear();
        foreach (var p in permissions) _app.Permissions.Granted.Add(p);
    }

    private async Task<Guid> Department(string code = "KN")
    {
        var created = await _app.Send(new CreateDepartmentCommand(code, $"Khoa {code}", null, null, new DateOnly(2020, 1, 1), null, null));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        return created.Value.Id;
    }

    private Task<OverrideRecordDto> Open(string table, Guid id) =>
        _app.Send(new GetOverrideRecordQuery(table, id, "Hỗ trợ người dùng")).ContinueWith(t => t.Result.Value);

    // ---------- giá trị và chính sách (thuần) ----------

    [Theory]
    [InlineData(typeof(int), "12", true)]
    [InlineData(typeof(int), "1.5", false)]
    [InlineData(typeof(decimal), "1234.50", true)]
    [InlineData(typeof(DateOnly), "2026-11-28", true)]
    [InlineData(typeof(DateOnly), "28/11/2026", false)]
    [InlineData(typeof(WorkflowInstanceStatus), "Approved", true)]
    [InlineData(typeof(WorkflowInstanceStatus), "3", false)]
    [InlineData(typeof(WorkflowInstanceStatus), "approved", false)]
    [InlineData(typeof(bool), "true", true)]
    [InlineData(typeof(Guid), "00000000-0000-0000-0000-000000000000", false)]
    public void Values_are_parsed_strictly_by_column_type(Type type, string raw, bool ok) =>
        Assert.Equal(ok, CorrectionValues.Parse("Cot", type, raw, nullable: false, maxLength: null).IsSuccess);

    [Fact]
    public void Required_and_length_rules_apply()
    {
        Assert.Equal("OVERRIDE_VALUE_INVALID", CorrectionValues.Parse("Ten", typeof(string), "", false, 10).Error.Code);
        Assert.Equal("OVERRIDE_VALUE_INVALID", CorrectionValues.Parse("Ten", typeof(string), new string('x', 11), false, 10).Error.Code);
        Assert.Null(CorrectionValues.Parse("Ngay", typeof(DateOnly?), "", true, null).Value);
        Assert.Equal("2026-11-28", CorrectionValues.Format(new DateOnly(2026, 11, 28)));
    }

    [Fact]
    public void Policy_hides_secrets_and_protects_own_account_and_roles()
    {
        Assert.True(CorrectionPolicy.IsSecretColumn("Zalo_OA_Connection_Refresh_Token", null));
        Assert.True(CorrectionPolicy.IsSecretColumn("Document_Version_Storage_Key", null));
        Assert.True(CorrectionPolicy.IsSecretColumn("Any", new CatalogField("x", null, null, Internal: true)));
        Assert.False(CorrectionPolicy.IsSecretColumn("Employee_Name", null));
        Assert.Contains("Security.User_Credential", CorrectionPolicy.HiddenTables);
        Assert.Contains("Platform.Audit_Log", CorrectionPolicy.HiddenTables);
        Assert.Equal("PAY.PayrollLine.Read", CorrectionPolicy.TablePermission("Payroll", "Payroll_Line"));

        var me = Guid.NewGuid();
        var role = Guid.NewGuid();
        var roles = new HashSet<Guid> { role };
        Assert.NotNull(CorrectionPolicy.SelfProtection("Security", "User", me, new Dictionary<string, string?>(), me, roles));
        Assert.NotNull(CorrectionPolicy.SelfProtection("Security", "Role_Permission", Guid.NewGuid(),
            new Dictionary<string, string?> { ["Role_ID"] = role.ToString() }, me, roles));
        Assert.NotNull(CorrectionPolicy.SelfProtection("Security", "Delegation", Guid.NewGuid(),
            new Dictionary<string, string?> { ["To_User_ID"] = me.ToString() }, me, roles));
        Assert.Null(CorrectionPolicy.SelfProtection("Security", "User", Guid.NewGuid(), new Dictionary<string, string?>(), me, roles));
        Assert.Null(CorrectionPolicy.SelfProtection("Organization", "Department", me, new Dictionary<string, string?>(), me, roles));
    }

    // ---------- quyền theo mức ----------

    [Fact]
    public async Task Without_override_permission_every_tool_is_forbidden()
    {
        var department = await Department();
        Level();
        Assert.Equal("OVERRIDE_FORBIDDEN", (await _app.Send(new ListOverrideTablesQuery())).Error.Code);
        Assert.Equal("OVERRIDE_FORBIDDEN", (await _app.Send(new GetOverrideRecordQuery("Organization.Department", department, "x"))).Error.Code);
        Assert.Equal("OVERRIDE_FORBIDDEN", (await _app.Send(new ListStuckWorkflowsQuery(null))).Error.Code);

        // Quyền chỉ tác dụng toàn công ty (CompanyWideOnly): phạm vi đơn vị không mở được công cụ.
        _app.Permissions.Scopes[PlatformPermissions.Override.Edit] = [new(Ems.BuildingBlocks.Application.Security.ScopeTypes.Department, department)];
        Assert.Equal("OVERRIDE_FORBIDDEN", (await _app.Send(new ListOverrideTablesQuery())).Error.Code);
    }

    [Fact]
    public async Task Level_1_reads_with_a_logged_reason_but_cannot_edit()
    {
        var department = await Department("KCC");
        Level(PlatformPermissions.Override.Read, "ORG.Department.Read"); // Chốt bảo mật 2026-12-06: mọi bảng cần quyền đọc riêng của bảng ngoài quyền vượt quyền.

        var tables = (await _app.Send(new ListOverrideTablesQuery())).Value;
        Assert.Contains(tables, t => t.Key == "Organization.Department" && t.Accessible && t.Module == "ORG");
        Assert.DoesNotContain(tables, t => t.Key == "Security.User_Credential" || t.Key == "Platform.Audit_Log");
        Assert.Contains(tables, t => t.Schema == "Payroll" && !t.Accessible); // lương cần quyền PAY riêng

        var rows = (await _app.Send(new SearchOverrideRecordsQuery("Organization.Department", "KCC"))).Value;
        Assert.Equal(department, Assert.Single(rows).Id);
        Assert.Contains("KCC", rows[0].Summary);

        var record = await Open("Organization.Department", department);
        Assert.Equal("Cần mức 3 để sửa.", record.ProtectedReason);
        Assert.Equal("Khoa KCC", record.Values["Department_Name"]);
        Assert.Contains(record.Fields, f => f.Column == "Department_Name" && f.Label != "Department_Name");
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Admin_Override.Read" && a.ResourceId == department
                                                                    && a.BeforeAfter!.Contains("Hỗ trợ người dùng"))));

        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new GetOverrideRecordQuery("Organization.Department", department, " "))).Error.Code);
        var edit = await _app.Send(new UpdateOverrideRecordCommand("Organization.Department", department, Convert.FromBase64String(record.RowVersion),
            new Dictionary<string, string?> { ["Department_Name"] = "Đổi" }, "Sửa tên"));
        Assert.Equal("OVERRIDE_FORBIDDEN", edit.Error.Code);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new SearchOverrideRecordsQuery("Payroll.Payroll_Line", null))).Error.Type);
    }

    [Fact]
    public async Task Level_3_edits_fields_and_status_with_reason_audit_and_concurrency_check()
    {
        var department = await Department("KN");
        Level(PlatformPermissions.Override.Edit, "ORG.Department.Read"); // Chốt bảo mật 2026-12-06: mọi bảng cần quyền đọc riêng của bảng ngoài quyền vượt quyền.
        var record = await Open("Organization.Department", department);
        Assert.Null(record.ProtectedReason);
        // Chốt bảo mật 2026-12-06 (đổi quy tắc cũ "sửa được trạng thái"): cột trạng thái chỉ xem – đổi trạng thái qua máy trạng thái của phân hệ.
        Assert.Contains(record.Fields, f => f.Column == "Department_Status" && f.Kind == CorrectionKinds.Enum && !f.Editable && f.Options!.Contains("Active"));
        Assert.Contains(record.Fields, f => f.Column == "Department_ID" && !f.Editable);

        var edited = await _app.Send(new UpdateOverrideRecordCommand("Organization.Department", department, Convert.FromBase64String(record.RowVersion),
            new Dictionary<string, string?> { ["Department_Name"] = "Khoa Nội tổng hợp" }, "Sai tên khi nhập"));
        Assert.True(edited.IsSuccess, edited.IsFailure ? edited.Error.Message : null);
        Assert.Equal("Khoa Nội tổng hợp", edited.Value.Values["Department_Name"]);
        Assert.Equal(record.Values["Department_Status"], (await _app.Org(db => db.Departments.SingleAsync(d => d.Id == department))).Status.ToString()); // trạng thái không đổi
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Admin_Override.Edit" && a.ResourceId == department
                                                                    && a.BeforeAfter!.Contains("Sai tên khi nhập") && a.BeforeAfter.Contains("Khoa KN"))));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Update" && a.ResourceId == department))); // trước/sau tự động

        // Row_Version không khớp → không ghi đè (InMemory không đổi Row_Version; bản cũ thật kiểm ở IntegrationTests).
        var stale = await _app.Send(new UpdateOverrideRecordCommand("Organization.Department", department, [1, 2, 3, 4, 5, 6, 7, 8],
            new Dictionary<string, string?> { ["Department_Name"] = "Ghi đè" }, "Thử"));
        Assert.Equal("VERSION_MISMATCH", stale.Error.Code);
        Assert.Equal("Khoa Nội tổng hợp", (await _app.Org(db => db.Departments.SingleAsync(d => d.Id == department))).Name);
    }

    [Fact]
    public async Task Level_3_rejects_bad_values_system_columns_and_missing_references()
    {
        var department = await Department();
        Level(PlatformPermissions.Override.Edit, "ORG.Department.Read"); // Chốt bảo mật 2026-12-06: mọi bảng cần quyền đọc riêng của bảng ngoài quyền vượt quyền.
        var record = await Open("Organization.Department", department);
        var version = Convert.FromBase64String(record.RowVersion);
        Task<Result<OverrideRecordDto>> Edit(string column, string? value) => _app.Send(new UpdateOverrideRecordCommand("Organization.Department",
            department, version, new Dictionary<string, string?> { [column] = value }, "Thử"));

        Assert.Equal("OVERRIDE_FIELD_NOT_EDITABLE", (await Edit("Department_Status", "Inactive")).Error.Code); // cột trạng thái chỉ xem (2026-12-06)
        Assert.Equal("OVERRIDE_VALUE_INVALID", (await Edit("Parent_Department_ID", "khong-phai-guid")).Error.Code);
        Assert.Equal("OVERRIDE_FIELD_NOT_EDITABLE", (await Edit("Company_ID", Guid.NewGuid().ToString())).Error.Code);
        Assert.Equal("OVERRIDE_FIELD_NOT_EDITABLE", (await Edit("Khong_Co", "x")).Error.Code);
        Assert.Equal(CommonErrors.ReferenceNotFound("Department", "Parent_Department_ID").Code,
            (await Edit("Parent_Department_ID", Guid.NewGuid().ToString())).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new UpdateOverrideRecordCommand("Organization.Department", department, version,
            new Dictionary<string, string?>(), "Thử"))).Error.Code);
    }

    [Fact]
    public async Task Sensitive_fields_are_masked_and_append_only_tables_are_read_only()
    {
        var employee = (await _app.Send(new CreateEmployeeCommand("NV-1", "Nguyễn A", null, null, null, "079200001234", null))).Value;
        Level(PlatformPermissions.Override.Edit, "HR.Employee.Read"); // Chốt bảo mật 2026-12-06: mọi bảng cần quyền đọc riêng của bảng ngoài quyền vượt quyền.
        var record = await Open("Human_Resource.Employee", employee.Id);
        Assert.Equal("••••••", record.Values["Employee_Identity_Number"]);
        Assert.Contains(record.Fields, f => f.Column == "Employee_Identity_Number" && f.Masked && !f.Editable);
        Assert.Equal("OVERRIDE_FIELD_NOT_EDITABLE", (await _app.Send(new UpdateOverrideRecordCommand("Human_Resource.Employee", employee.Id,
            Convert.FromBase64String(record.RowVersion), new Dictionary<string, string?> { ["Employee_Identity_Number"] = "1" }, "Thử"))).Error.Code);

        _app.Permissions.Granted.Add("HR.Employee.Identity");
        Assert.Equal("079200001234", (await Open("Human_Resource.Employee", employee.Id)).Values["Employee_Identity_Number"]);

        var tables = (await _app.Send(new ListOverrideTablesQuery())).Value;
        Assert.Contains(tables, t => t.Key == "Security.Session_Revocation" && t.ReadOnlyReason != null); // bảng chỉ thêm
        Assert.Contains(tables, t => t.Key == "Platform.System_Setting" && t.ReadOnlyReason != null);
    }

    [Fact]
    public async Task Own_account_and_held_roles_cannot_be_edited_with_the_tool()
    {
        var me = await _app.Sec(async db =>
        {
            var user = User.Create(_app.User.CompanyId, "quantri", UserType.Service, null, null);
            var role = Role.Create(_app.User.CompanyId, "QT", "Quản trị");
            db.Users.Add(user);
            db.Roles.Add(role);
            db.UserRoles.Add(UserRole.Create(_app.User.CompanyId, user.Id, role.Id, RoleScopeType.Company, null, _app.Clock.Now.AddDays(-1), null));
            await db.SaveChangesAsync();
            return (user.Id, role.Id);
        });
        _app.User.UserId = me.Item1;
        Level(PlatformPermissions.Override.Edit, "IAM.User.Read", "IAM.Role.Read"); // Chốt bảo mật 2026-12-06: mọi bảng cần quyền đọc riêng của bảng ngoài quyền vượt quyền.

        var own = await Open("Security.User", me.Item1);
        Assert.NotNull(own.ProtectedReason);
        var edit = await _app.Send(new UpdateOverrideRecordCommand("Security.User", me.Item1, Convert.FromBase64String(own.RowVersion),
            new Dictionary<string, string?> { ["User_Status"] = "Active" }, "Tự sửa"));
        Assert.Equal("OVERRIDE_SELF_FORBIDDEN", edit.Error.Code);
        Assert.NotNull((await Open("Security.Role", me.Item2)).ProtectedReason);
        Assert.Equal("OVERRIDE_SELF_FORBIDDEN", (await _app.Send(new OverrideGrantRoleCommand(me.Item1, me.Item2, _app.Clock.Now.AddDays(1), "x"))).Error.Code);
    }

    [Fact]
    public async Task Every_table_needs_its_own_read_permission_and_amounts_are_read_only()
    {
        // Phủ mọi phân hệ có công cụ quản trị dữ liệu (không chỉ 5 phân hệ của các ca khác).
        using var all = new TestApp(configure: s =>
        {
            s.AddDataCorrection<OrganizationDbContext>();
            s.AddDataCorrection<SecurityDbContext>();
            s.AddDataCorrection<HumanResourceDbContext>();
            s.AddDataCorrection<PlatformDbContext>();
            s.AddDataCorrection<PayrollDbContext>();
            s.AddDataCorrection<Ems.Modules.TimeAttendance.Infrastructure.Persistence.TimeDbContext>();
            s.AddDataCorrection<Ems.Modules.Asset.Infrastructure.Persistence.AssetDbContext>();
            s.AddDataCorrection<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>();
            s.AddDataCorrection<Ems.Modules.Documents.Infrastructure.Persistence.DocumentsDbContext>();
            s.AddDataCorrection<Ems.Modules.Training.Infrastructure.Persistence.TrainingDbContext>();
            s.AddDataCorrection<Ems.Modules.Finance.Infrastructure.Persistence.FinanceDbContext>();
            s.AddDataCorrection<Ems.Modules.Purchase.Infrastructure.Persistence.PurchaseDbContext>();
            s.AddDataCorrection<Ems.Modules.Risks.Infrastructure.Persistence.RisksDbContext>();
            s.AddDataCorrection<Ems.Modules.Cases.Infrastructure.Persistence.CasesDbContext>();
            s.AddDataCorrection<Ems.Modules.Customers.Infrastructure.Persistence.CustomersDbContext>();
            s.AddDataCorrection<Ems.Modules.Inventory.Infrastructure.Persistence.InventoryDbContext>();
            s.AddDataCorrection<Ems.Modules.Projects.Infrastructure.Persistence.ProjectsDbContext>();
        });
        all.Permissions.AllowAll = false;
        all.Permissions.Granted.Add(PlatformPermissions.Override.Edit);
        var tables = (await all.Send(new ListOverrideTablesQuery())).Value;
        var department = await Department("KX");
        Level(PlatformPermissions.Override.Edit);
        // Mọi bảng đều xác định được quyền đọc riêng; chỉ có quyền vượt quyền thì không bảng nào mở được.
        var unresolved = tables.Where(t => t.RequiredPermission is null).Select(t => t.Key).ToList();
        Assert.True(unresolved.Count == 0, string.Join(", ", unresolved));
        Assert.DoesNotContain(tables, t => t.Accessible);
        Assert.Equal("OVERRIDE_TABLE_FORBIDDEN", (await _app.Send(new GetOverrideRecordQuery("Organization.Department", department, "x"))).Error.Code);
        // Bảng con theo tiền tố: quyền đọc của thực thể cha.
        Assert.Equal("ORG.Department.Read", CorrectionPolicy.DerivedTablePermission("ORG", "Department", new HashSet<string> { "ORG.Department.Read" }));
        Assert.Equal("HR.Employee.Read", CorrectionPolicy.DerivedTablePermission("HR", "Employee_Bank_Account", new HashSet<string> { "HR.Employee.Read" }));
        Assert.Null(CorrectionPolicy.DerivedTablePermission("HR", "Khong_Co", new HashSet<string>()));
        // Cột số (tiền, số lượng) và cột trạng thái chỉ xem.
        Assert.True(CorrectionPolicy.IsProtectedColumn(new CorrectionField("Payroll_Line_Net_Amount", "NetAmount", CorrectionKinds.Decimal, false, null, null, false)));
        Assert.True(CorrectionPolicy.IsProtectedColumn(new CorrectionField("User_Status", "Status", CorrectionKinds.Enum, false, null, ["Active"], false)));
        Assert.False(CorrectionPolicy.IsProtectedColumn(new CorrectionField("Department_Name", "Name", CorrectionKinds.Text, false, 200, null, false)));
    }

    // ---------- mức 2: gỡ kẹt quy trình ----------

    [Fact]
    public async Task Level_2_lists_stuck_processes_and_reassigns_a_pending_step()
    {
        var a = await _app.Sec(async db => { var u = User.Create(_app.User.CompanyId, "nguoiduyet", UserType.Service, null, null); db.Users.Add(u); await db.SaveChangesAsync(); return u.Id; });
        var b = await _app.Sec(async db => { var u = User.Create(_app.User.CompanyId, "nguoithay", UserType.Service, null, null); db.Users.Add(u); await db.SaveChangesAsync(); return u.Id; });
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT-VB", "Duyệt văn bản", "Document"))).Value;
        var draft = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id,
            $$"""{ "steps": [ { "code": "CAP_1", "order": 1, "approver": { "type": "Users", "userIds": ["{{a}}"] } } ] }""", _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new ActivateWorkflowVersionCommand(draft.Id, Convert.FromBase64String(draft.RowVersion)));
        var document = (await _app.Send(new CreateDocumentCommand("VB-1", "Văn bản", "Quy_Trinh", "Noi_Bo"))).Value;
        await _app.Send(new UploadDocumentVersionCommand(document.Id, "a.pdf", new MemoryStream("%PDF-x"u8.ToArray()), null, null));
        var instance = (await _app.Send(new SubmitDocumentCommand(document.Id))).Value;
        // Người duyệt bị khóa → hồ sơ kẹt.
        await _app.Sec(async db => { (await db.Users.SingleAsync(u => u.Id == a)).Lock("Nghỉ việc", _app.Clock.Now); await db.SaveChangesAsync(); return 0; });

        Level(PlatformPermissions.Override.Read);
        Assert.Equal("OVERRIDE_FORBIDDEN", (await _app.Send(new ListStuckWorkflowsQuery(null))).Error.Code);
        Level(PlatformPermissions.Override.Workflow);
        var stuck = Assert.Single((await _app.Send(new ListStuckWorkflowsQuery(null))).Value);
        Assert.Equal(instance.Id, stuck.InstanceId);
        Assert.Contains("InactiveAssignee", stuck.Problems);
        var task = Assert.Single(stuck.PendingTasks);
        Assert.False(task.AssigneeActive);

        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new ReassignWorkflowTaskCommand(task.TaskId, b, ""))).Error.Code);
        Assert.Equal(CommonErrors.ReferenceNotFound("User", "newUserId").Code, (await _app.Send(new ReassignWorkflowTaskCommand(task.TaskId, a, "Người cũ bị khóa"))).Error.Code);
        var moved = await _app.Send(new ReassignWorkflowTaskCommand(task.TaskId, b, "Người duyệt nghỉ việc"));
        Assert.True(moved.IsSuccess, moved.IsFailure ? moved.Error.Code : null);
        Assert.Equal(b, (await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.Id == task.TaskId))).AssignedUserId);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a2 => a2.Action == "Admin_Override.Workflow" && a2.BeforeAfter!.Contains("nghỉ việc"))));
        Assert.Empty((await _app.Send(new ListStuckWorkflowsQuery(null))).Value); // hết kẹt

        // Người trình không được nhận bước cuối (FR-SYS-004).
        Assert.Equal(PlatformErrors.SelfApprovalForbidden.Code,
            (await _app.Send(new ReassignWorkflowTaskCommand(task.TaskId, _app.User.UserId, "Thử"))).Error.Code);
    }

    public void Dispose() => _app.Dispose();
}
