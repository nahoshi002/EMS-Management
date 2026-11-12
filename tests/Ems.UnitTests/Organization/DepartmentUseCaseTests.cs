using Ems.BuildingBlocks.Application.Paging;
using Ems.Modules.Organization.Application.Branches;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Domain.Departments;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Organization;

/// <summary>Chạy qua pipeline thật: phân quyền → kiểm tra dữ liệu → handler → SaveChanges (Audit_Log cùng transaction).</summary>
public sealed class DepartmentUseCaseTests : IDisposable
{
    private readonly TestApp _app = new();

    private static CreateDepartmentCommand NewDepartment(string code, Guid? parent = null, Guid? branch = null) =>
        new(code, $"Phòng {code}", branch, parent, new DateOnly(2026, 1, 1), null, null);

    [Fact]
    public async Task SQ00_create_writes_business_row_and_audit_log_in_same_save()
    {
        var result = await _app.Send(NewDepartment("KHTH"));

        Assert.True(result.IsSuccess);
        var audit = await _app.Org(db => db.AuditLogs.SingleAsync());
        Assert.Equal("Department", audit.ResourceType);
        Assert.Equal("Create", audit.Action);
        Assert.Equal(result.Value.Id, audit.ResourceId);
        Assert.Equal(_app.User.UserId, audit.ActorUserId);
        Assert.Equal(_app.User.CompanyId, audit.CompanyId);
        Assert.Equal("test-correlation", audit.CorrelationId);
        Assert.Contains("KHTH", audit.BeforeAfter);

        var created = await _app.Org(db => db.Departments.SingleAsync());
        Assert.Equal(_app.Clock.Now, created.CreatedAt);
        Assert.Equal(_app.User.UserId, created.CreatedByUserId);
    }

    [Fact]
    public async Task FR_ORG_001_duplicate_code_in_company_is_rejected_with_409()
    {
        await _app.Send(NewDepartment("KHTH"));
        var duplicate = await _app.Send(NewDepartment("KHTH"));

        Assert.Equal(ErrorType.Conflict, duplicate.Error.Type);
        Assert.Equal("DEPARTMENT_DUPLICATE_CODE", duplicate.Error.Code);
    }

    [Fact]
    public async Task FR_ORG_001_same_code_is_allowed_in_another_company()
    {
        await _app.Send(NewDepartment("KHTH"));
        _app.User.CompanyId = Guid.NewGuid();

        Assert.True((await _app.Send(NewDepartment("KHTH"))).IsSuccess);
    }

    [Fact]
    public async Task BR_DATA_01_department_of_another_company_is_not_found()
    {
        var created = await _app.Send(NewDepartment("KHTH"));
        _app.User.CompanyId = Guid.NewGuid();

        var read = await _app.Send(new GetDepartmentQuery(created.Value.Id));

        Assert.Equal(ErrorType.NotFound, read.Error.Type);
    }

    [Fact]
    public async Task BR_DATA_01_cannot_reference_branch_of_another_company()
    {
        var branch = await _app.Send(new CreateBranchCommand("CN1", "Chi nhánh 1", null));
        _app.User.CompanyId = Guid.NewGuid();

        var result = await _app.Send(NewDepartment("KHTH", branch: branch.Value.Id));

        Assert.Equal(ErrorType.BusinessRule, result.Error.Type);
        Assert.Equal("BRANCH_REFERENCE_NOT_FOUND", result.Error.Code);
    }

    [Fact]
    public async Task BR_ORG_01_update_that_creates_cycle_is_rejected_with_422()
    {
        var root = await _app.Send(NewDepartment("A"));
        var child = await _app.Send(NewDepartment("B", parent: root.Value.Id));

        var dto = root.Value;
        var result = await _app.Send(new UpdateDepartmentCommand(dto.Id, Convert.FromBase64String(dto.RowVersion), dto.Code, dto.Name,
            null, child.Value.Id, dto.EffectiveFrom, null, null));

        Assert.Equal(ErrorType.BusinessRule, result.Error.Type);
        Assert.Equal("ORG_DEPARTMENT_CYCLE", result.Error.Code);
    }

    [Fact]
    public async Task BR_DATA_02_stale_row_version_returns_412()
    {
        var created = await _app.Send(NewDepartment("KHTH"));
        var dto = created.Value;

        var result = await _app.Send(new UpdateDepartmentCommand(dto.Id, [9, 9, 9, 9], dto.Code, "Tên mới",
            null, null, dto.EffectiveFrom, null, null));

        Assert.Equal(ErrorType.PreconditionFailed, result.Error.Type);
        Assert.Equal("VERSION_MISMATCH", result.Error.Code);
    }

    [Fact]
    public async Task Update_records_before_and_after_values_in_audit_log()
    {
        var dto = (await _app.Send(NewDepartment("KHTH"))).Value;

        var updated = await _app.Send(new UpdateDepartmentCommand(dto.Id, Convert.FromBase64String(dto.RowVersion), dto.Code, "Tên mới",
            null, null, dto.EffectiveFrom, null, null));

        Assert.True(updated.IsSuccess);
        var audit = await _app.Org(db => db.AuditLogs.SingleAsync(a => a.Action == "Update"));
        Assert.Contains("Tên mới", audit.BeforeAfter);
        Assert.Contains("Phòng KHTH", audit.BeforeAfter);
    }

    [Fact]
    public async Task AC12_unauthenticated_request_returns_401()
    {
        _app.User.IsAuthenticated = false;
        var result = await _app.Send(NewDepartment("KHTH"));
        Assert.Equal(ErrorType.Unauthorized, result.Error.Type);
    }

    [Fact]
    public async Task AC12_missing_permission_is_denied_and_recorded()
    {
        _app.Permissions.AllowAll = false;

        var result = await _app.Send(NewDepartment("KHTH"));

        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        var record = Assert.Single(_app.Denied.Records);
        Assert.Equal("ORG.Department.Create", record.Permission);
        Assert.Equal(0, await _app.Org(db => db.Departments.IgnoreQueryFilters().CountAsync()));
    }

    [Fact]
    public async Task Invalid_input_returns_400_with_field_errors()
    {
        var result = await _app.Send(NewDepartment(""));

        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.True(result.Error.FieldErrors!.ContainsKey("code"));
    }

    [Fact]
    public async Task List_rejects_sort_field_outside_whitelist()
    {
        var result = await _app.Send(new ListDepartmentsQuery(new PageRequest(1, 20, "rowVersion"), null, null, null, null, null));
        Assert.Equal("INVALID_SORT_FIELD", result.Error.Code);
    }

    [Fact]
    public async Task List_filters_by_effective_date_and_pages()
    {
        await _app.Send(NewDepartment("A"));
        await _app.Send(new CreateDepartmentCommand("OLD", "Cũ", null, null, new DateOnly(2020, 1, 1), new DateOnly(2021, 1, 1), null));

        var result = await _app.Send(new ListDepartmentsQuery(new PageRequest(1, 1), null, null, null, null, new DateOnly(2026, 6, 1)));

        Assert.Equal(1, result.Value.TotalCount);
        Assert.Equal("A", Assert.Single(result.Value.Items).Code);
    }

    [Fact]
    public async Task Tree_nests_children_under_parent()
    {
        var root = await _app.Send(NewDepartment("A"));
        var child = await _app.Send(NewDepartment("B", parent: root.Value.Id));
        await _app.Send(NewDepartment("C-CHUA-DUYET", parent: root.Value.Id)); // phương án chưa duyệt: không vào cây mặc định
        await _app.ApproveAsync("Department", root.Value.Id);
        await _app.ApproveAsync("Department", child.Value.Id);

        var tree = await _app.Send(new GetDepartmentTreeQuery(null, false));

        var node = Assert.Single(tree.Value);
        Assert.Equal("A", node.Code);
        Assert.Equal("B", Assert.Single(node.Children).Code);
    }

    [Fact]
    public async Task Rule_10_hard_delete_is_blocked()
    {
        await _app.Send(NewDepartment("KHTH"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _app.Org(async db =>
        {
            db.Departments.Remove(await db.Departments.SingleAsync());
            return await db.SaveChangesAsync();
        }));
    }

    public void Dispose() => _app.Dispose();
}
