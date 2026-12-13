using Ems.BuildingBlocks.Application.Behaviors;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Cases.Application;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Security;

/// <summary>
/// LN-C17 (chốt 2026-12-12, AC12 "Từ chối và ghi nhật ký"): yêu cầu trả 404 vì hồ sơ có thật trong công ty nhưng ngoài phạm vi quyền → vẫn 404, ghi đúng một dòng
/// "Access_Denied" (Out_Of_Scope, loại + mã hồ sơ); mã không tồn tại → không ghi. Kiểm chung ở pipeline cho mọi phân hệ (không chỉ DOC/EML).
/// </summary>
public sealed class OutOfScopeAuditTests : IDisposable
{
    private readonly TestApp _app = new();

    // ---- qua pipeline thật (InMemory) ----

    [Fact]
    public async Task LN_C17_AC12_hr_employee_outside_scope_returns_404_and_logs_one_access_denied()
    {
        var other = (await _app.Send(new CreateEmployeeCommand("NV09", "Nhân viên khác", null, null, null, null, null))).Value;
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = Guid.NewGuid(); // không gắn hồ sơ nhân viên nào

        var result = await _app.Send(new GetEmployeeQuery(other.Id));

        Assert.Equal((ErrorType.NotFound, "EMPLOYEE_NOT_FOUND"), (result.Error.Type, result.Error.Code));
        Assert.Equal(("Employee", other.Id, HumanResourcePermissions.Employee.Read), Assert.Single(_app.Denied.OutOfScope));
        Assert.Empty(_app.Denied.Records); // không phải lượt thiếu quyền hành động
    }

    [Fact]
    public async Task LN_C17_AC12_non_existent_id_returns_404_without_log()
    {
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Read] = [new PermissionScope(ScopeTypes.Self, null)];

        var result = await _app.Send(new GetEmployeeQuery(Guid.NewGuid()));

        Assert.Equal(ErrorType.NotFound, result.Error.Type);
        Assert.Empty(_app.Denied.OutOfScope);
    }

    [Fact]
    public async Task LN_C17_AC12_record_of_another_company_is_not_logged()
    {
        var other = (await _app.Send(new CreateEmployeeCommand("NV09", "Nhân viên công ty A", null, null, null, null, null))).Value;
        _app.User.CompanyId = Guid.NewGuid(); // người gọi ở công ty khác: hồ sơ "không tồn tại" với họ

        var result = await _app.Send(new GetEmployeeQuery(other.Id));

        Assert.Equal(ErrorType.NotFound, result.Error.Type);
        Assert.Empty(_app.Denied.OutOfScope);
    }

    [Fact]
    public async Task LN_C17_AC12_in_scope_record_is_found_and_not_logged()
    {
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nhân viên", null, null, null, null, null))).Value;

        var result = await _app.Send(new GetEmployeeQuery(employee.Id));

        Assert.True(result.IsSuccess);
        Assert.Empty(_app.Denied.OutOfScope);
    }

    [Fact]
    public async Task LN_C17_AC12_case_outside_scope_returns_404_and_logs_one_access_denied()
    {
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Người gửi", null, null, null, null, null))).Value;
        _app.User.UserId = (await _app.Send(new CreateUserCommand("nv01", "Employee", employee.Id, null))).Value.Id; // hồ sơ nội bộ cần nhân viên gắn tài khoản
        var draft = await _app.Send(new CreateCaseCommand(null, "Khieu_Nai", "Thuong", null, "Máy chấm công hỏng"));
        Assert.True(draft.IsSuccess, draft.IsFailure ? draft.Error.Code : null);
        _app.Permissions.Scopes[CasePermissions.CaseRead] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = Guid.NewGuid();

        var outside = await _app.Send(new GetCaseQuery(draft.Value.Case.Id));
        var missing = await _app.Send(new GetCaseQuery(Guid.NewGuid()));

        Assert.Equal(ErrorType.NotFound, outside.Error.Type);
        Assert.Equal(ErrorType.NotFound, missing.Error.Type);
        Assert.Equal(("Case", draft.Value.Case.Id, CasePermissions.CaseRead), Assert.Single(_app.Denied.OutOfScope));
    }

    // ---- bộ kiểm quyền trực tiếp (nhánh biên) ----

    [RequirePermission("HR.Employee.Read")]
    private sealed record EmployeeProbe(Guid Id) : IQuery<int>;

    [RequirePermission("HR.Employee.Read")]
    private sealed record ContractProbe(Guid Id, Guid EmployeeId) : IQuery<int>;

    [RequirePermission("CASE.Portal.Use")]
    private sealed record PortalProbe(Guid Id) : IQuery<int>;

    [RequirePermission("HR.Employee.Read")]
    private sealed record NoIdProbe(string Code) : IQuery<int>;

    private sealed class StubExistence(bool? exists, bool throws = false) : IRecordExistence
    {
        public List<(RecordTable Table, Guid Id, Guid CompanyId)> Calls { get; } = [];

        public Task<bool?> ExistsInCompanyAsync(RecordTable table, Guid id, Guid companyId, CancellationToken cancellationToken = default)
        {
            Calls.Add((table, id, companyId));
            if (throws) throw new InvalidOperationException("CSDL lỗi");
            return Task.FromResult(exists);
        }
    }

    private sealed class BackgroundUser : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public Guid UserId { get; } = Guid.NewGuid();
        public Guid CompanyId { get; } = Guid.NewGuid();
        public string? LoginName => "system";
        public bool IsBackground => true;
    }

    private static Task<Result<int>> RunAsync<TRequest>(TRequest request, IRecordExistence existence, RecordingAccessDeniedRecorder recorder,
        IScopeDenials? denials = null, ICurrentUser? user = null, Error? error = null) where TRequest : IRequest<Result<int>>
    {
        var behavior = new AuthorizationBehavior<TRequest, Result<int>>(user ?? new FakeCurrentUser(), new FakePermissionService(), recorder,
            denials ?? new ScopeDenials(), existence);
        return behavior.Handle(request, () => Task.FromResult<Result<int>>(error ?? CommonErrors.NotFound("Employee")), CancellationToken.None);
    }

    [Fact]
    public async Task LN_C17_generic_check_uses_catalog_table_and_request_id()
    {
        var existence = new StubExistence(true);
        var recorder = new RecordingAccessDeniedRecorder();
        var user = new FakeCurrentUser();
        var id = Guid.NewGuid();

        var result = await RunAsync(new EmployeeProbe(id), existence, recorder, user: user);

        Assert.Equal(ErrorType.NotFound, result.Error.Type);
        var call = Assert.Single(existence.Calls);
        Assert.Equal((new RecordTable("Human_Resource", "Employee", "Employee_ID"), id, user.CompanyId), call);
        Assert.Equal(("Employee", id, "HR.Employee.Read"), Assert.Single(recorder.OutOfScope));
    }

    [Fact]
    public async Task LN_C17_resource_named_id_property_wins_over_Id()
    {
        var existence = new StubExistence(true);
        var recorder = new RecordingAccessDeniedRecorder();
        var employeeId = Guid.NewGuid();

        await RunAsync(new ContractProbe(Guid.NewGuid(), employeeId), existence, recorder);

        Assert.Equal(employeeId, Assert.Single(existence.Calls).Id);
        Assert.Equal(employeeId, Assert.Single(recorder.OutOfScope).ResourceId);
    }

    [Fact]
    public async Task LN_C17_explicit_module_report_is_logged_once_without_generic_check()
    {
        var existence = new StubExistence(true);
        var recorder = new RecordingAccessDeniedRecorder();
        var denials = new ScopeDenials();
        var documentId = Guid.NewGuid();
        denials.OutOfScope("Document", documentId);

        await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, denials);
        await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, denials); // yêu cầu lồng nhau cùng scope

        Assert.Equal(("Document", documentId), (Assert.Single(recorder.OutOfScope).Resource, recorder.OutOfScope[0].ResourceId));
        Assert.Empty(existence.Calls);
    }

    [Fact]
    public async Task LN_C17_at_most_one_generic_entry_per_request_scope()
    {
        var existence = new StubExistence(true);
        var recorder = new RecordingAccessDeniedRecorder();
        var denials = new ScopeDenials();

        await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, denials);
        await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, denials);

        Assert.Single(recorder.OutOfScope);
    }

    [Fact]
    public async Task LN_C17_unknown_existence_or_missing_record_is_not_logged()
    {
        var recorder = new RecordingAccessDeniedRecorder();

        await RunAsync(new EmployeeProbe(Guid.NewGuid()), new StubExistence(null), recorder);
        await RunAsync(new EmployeeProbe(Guid.NewGuid()), new StubExistence(false), recorder);

        Assert.Empty(recorder.OutOfScope);
    }

    [Fact]
    public async Task LN_C17_existence_failure_keeps_404_and_logs_nothing()
    {
        var recorder = new RecordingAccessDeniedRecorder();

        var result = await RunAsync(new EmployeeProbe(Guid.NewGuid()), new StubExistence(true, throws: true), recorder);

        Assert.Equal((ErrorType.NotFound, "EMPLOYEE_NOT_FOUND"), (result.Error.Type, result.Error.Code));
        Assert.Empty(recorder.OutOfScope);
    }

    [Fact]
    public async Task LN_C17_skips_portal_background_unresolvable_resource_and_requests_without_id()
    {
        var existence = new StubExistence(true);
        var recorder = new RecordingAccessDeniedRecorder();

        await RunAsync(new PortalProbe(Guid.NewGuid()), existence, recorder, error: CommonErrors.NotFound("Case"));
        await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, user: new BackgroundUser());
        await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, error: CommonErrors.NotFound("Payslip_View_Not_In_Model"));
        await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, error: Error.NotFound("HR_PHOTO_NOT_FOUND", "x"));
        await RunAsync(new NoIdProbe("NV01"), existence, recorder);

        Assert.Empty(existence.Calls);
        Assert.Empty(recorder.OutOfScope);
    }

    [Fact]
    public async Task LN_C17_unauthenticated_request_is_rejected_before_any_check()
    {
        var existence = new StubExistence(true);
        var recorder = new RecordingAccessDeniedRecorder();

        var result = await RunAsync(new EmployeeProbe(Guid.NewGuid()), existence, recorder, user: new FakeCurrentUser { IsAuthenticated = false });

        Assert.Equal(ErrorType.Unauthorized, result.Error.Type);
        Assert.Empty(existence.Calls);
        Assert.Empty(recorder.OutOfScope);
    }

    [Theory]
    [InlineData("PayrollPeriod", "Payroll", "Payroll_Period")]
    [InlineData("Payroll_Period", "Payroll", "Payroll_Period")]
    [InlineData("Case", "Service", "Case")]
    [InlineData("SLAPolicy", "Service", "SLA_Policy")]
    [InlineData("User", "Security", "User")]
    public void LN_C17_resource_type_resolves_to_catalog_table(string resource, string schema, string table)
    {
        var resolved = RecordTables.Resolve(resource);
        Assert.Equal(new RecordTable(schema, table, table + "_ID"), resolved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Employee]; DROP TABLE x;--")]
    [InlineData("NotAnEntity")]
    public void LN_C17_unknown_or_unsafe_resource_type_does_not_resolve(string? resource) => Assert.Null(RecordTables.Resolve(resource));

    [Fact]
    public void LN_C17_not_found_error_carries_resource_type_but_api_fields_are_unchanged()
    {
        var error = CommonErrors.NotFound("PayrollPeriod");
        Assert.Equal(("PAYROLL_PERIOD_NOT_FOUND", ErrorType.NotFound, "PayrollPeriod"), (error.Code, error.Type, error.ResourceType));
    }

    public void Dispose() => _app.Dispose();
}
