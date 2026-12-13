using System.Text;
using Ems.BuildingBlocks.Application.Banking;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Banking;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// Tài khoản nhận lương (kế hoạch bước 7 – chủ dự án chốt 2026-12-06), ca B1–B3, B8, G9: khai qua đề nghị sửa thông tin (FR-HR-008) cần chứng từ; tra tên qua
/// ngân hàng chỉ cảnh báo; duyệt → tài khoản mới Active, cũ Inactive (không xóa); số tài khoản che theo quyền HR.Employee.BankAccount. Dữ liệu giả.
/// </summary>
public sealed class BankAccountTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _hr, _approver, _employee, _employeeUser;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _hr = _app.User.UserId;
        var unit = (await _app.Send(new CreateDepartmentCommand("KKB", "Khoa Khám bệnh", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn Văn Đức", new DateOnly(1990, 1, 2), null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_employee, position, unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", _employee);
        _employeeUser = (await _app.Send(new CreateUserCommand("nv01", "Employee", _employee, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-tk", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand("QT-TK", "Duyệt sửa thông tin",
            "Employee_Change_Request"))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
        var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
            _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
    }

    /// <summary>Nhân viên khai → tải chứng từ → trình → người duyệt duyệt.</summary>
    private async Task<EmployeeBankAccountViewDto> DeclareAndApproveAsync(string bank, string number, string holder)
    {
        _app.User.UserId = _employeeUser;
        var account = (await _app.Send(new SubmitBankAccountCommand(bank, number, holder, null))).Value;
        Assert.True((await _app.Send(new AttachChangeRequestEvidenceCommand(account.ChangeRequestId, "sao-ke.pdf",
            new MemoryStream(Encoding.UTF8.GetBytes("%PDF- sao ke"))))).IsSuccess);
        var instance = (await _app.Send(new SubmitMyChangeRequestCommand(account.ChangeRequestId))).Value;
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instance.Id && t.Status == WorkflowTaskStatus.Pending));
        _app.User.UserId = _approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null)))
            .IsSuccess);
        await _app.RunWorkflowOutboxAsync();
        _app.User.UserId = _hr;
        return account;
    }

    [Fact]
    public void Bank_text_normalizes_vietnamese_names_and_masks_numbers()
    {
        Assert.Equal("NGUYEN VAN DUC", BankText.Normalize("  Nguyễn  Văn Đức "));
        Assert.Equal("••••6789", BankText.Mask("0123456789"));
        Assert.Equal(["VBA", "CTG", "BIDV", "VCB"], BankCatalog.All.Select(b => b.Code));
        Assert.Equal("970436", BankCatalog.Find("vcb")!.Bin);
    }

    [Theory]
    [InlineData("XYZ", "0123456789", "A", "bankCode")]
    [InlineData("VCB", "01234A6789", "A", "accountNumber")]
    [InlineData("VCB", "12345", "A", "accountNumber")]
    [InlineData("VCB", "12345678901234567890", "A", "accountNumber")]
    [InlineData("VCB", "0123456789", "  ", "holderName")]
    public async Task B2_invalid_bank_number_or_holder_is_rejected(string bank, string number, string holder, string field)
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var result = await _app.Send(new SubmitBankAccountCommand(bank, number, holder, null));
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal(field, result.Error.FieldErrors!.Keys.Single());
        Assert.False(await _app.Hr(db => db.EmployeeChangeRequests.AnyAsync()));
    }

    [Fact]
    public async Task B1_G9_name_mismatch_only_warns_and_bank_inquiry_result_is_recorded()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        _app.Bank.Inquire = (_, _) => new BankNameInquiry(BankInquiryOutcome.Found, "NGUYEN VAN DUNG");
        var mismatch = (await _app.Send(new SubmitBankAccountCommand("VCB", "0123456789", "Nguyen Van Duc", null))).Value;
        Assert.Equal((true, "Mismatch", "NGUYEN VAN DUNG", "Pending"), (mismatch.NameMatches, mismatch.NameCheck, mismatch.BankHolderName, mismatch.Status));
        var request = (await _app.Send(new GetChangeRequestQuery(mismatch.ChangeRequestId))).Value;
        Assert.True(request.BankAccount);
        Assert.True(request.NeedsEvidence);
        Assert.Equal(("BankAccount", null, "Vietcombank ••••6789 – NGUYEN VAN DUC"), (request.Items[0].Field, request.Items[0].OldValue, request.Items[0].NewValue));
        // Chưa có chứng từ → không trình được.
        Assert.Equal("HR_CHANGE_REQUEST_EVIDENCE_REQUIRED", (await _app.Send(new SubmitMyChangeRequestCommand(mismatch.ChangeRequestId))).Error.Code);
        // Không sửa đề nghị do hệ thống lập thành đề nghị thường.
        Assert.Equal("HR_CHANGE_REQUEST_LOCKED", (await _app.Send(new UpdateMyChangeRequestCommand(mismatch.ChangeRequestId, V(request.RowVersion),
            new Dictionary<string, string?> { ["Phone"] = "0909000111" }, "x"))).Error.Code);
        Assert.Equal("Cancelled", (await _app.Send(new CancelMyChangeRequestCommand(mismatch.ChangeRequestId, V(request.RowVersion)))).Value.Request.Status);
        Assert.Equal(EmployeeBankAccountStatus.Cancelled, (await _app.Hr(db => db.EmployeeBankAccounts.SingleAsync())).Status);

        // Tên chủ TK khác họ tên nhân viên → cảnh báo (không chặn); ngân hàng không tra được → ghi nhận "không tra được".
        _app.Bank.Inquire = (_, _) => new BankNameInquiry(BankInquiryOutcome.Unavailable, Message: "timeout");
        var other = await _app.Send(new SubmitBankAccountCommand("BIDV", "9876543210", "Tran Thi B", "Tài khoản của vợ"));
        Assert.True(other.IsSuccess);
        Assert.Equal((false, "Unavailable"), (other.Value.NameMatches, other.Value.NameCheck));
    }

    [Fact]
    public async Task B3_approval_activates_new_account_and_keeps_old_one_inactive()
    {
        await SeedAsync();
        var first = await DeclareAndApproveAsync("VCB", "0123456789", "Nguyễn Văn Đức");
        var active = await _app.Hr(db => db.EmployeeBankAccounts.SingleAsync(a => a.Id == first.Id));
        Assert.Equal((EmployeeBankAccountStatus.Active, _app.Clock.GetUtcNow()), (active.Status, active.ActivatedAt));

        var second = await DeclareAndApproveAsync("BIDV", "11112222333", "NGUYEN VAN DUC");
        var accounts = await _app.Hr(db => db.EmployeeBankAccounts.OrderBy(a => a.CreatedAt).ToListAsync());
        Assert.Equal([(first.Id, EmployeeBankAccountStatus.Inactive), (second.Id, EmployeeBankAccountStatus.Active)], accounts.Select(a => (a.Id, a.Status)));
        Assert.NotNull(accounts[0].DeactivatedAt);
        var request = (await _app.Send(new GetChangeRequestQuery(second.ChangeRequestId))).Value;
        Assert.Equal("Vietcombank ••••6789 – NGUYEN VAN DUC", request.Items[0].OldValue); // giá trị cũ là tài khoản trước đó (đã che)
        Assert.Equal("Nguyễn Văn Đức", (await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee))).Name); // mục BankAccount không đổi hồ sơ

        var salary = await _app.WithScope(sp => sp.GetRequiredService<IHumanResourceModuleApi>().GetSalaryAccountsAsync([_employee]));
        Assert.Equal(("BIDV", "11112222333"), (salary[_employee].BankCode, salary[_employee].AccountNumber));
    }

    [Fact]
    public async Task LN_C17_bank_account_of_change_request_outside_scope_logs_access_denied()
    {
        await SeedAsync();
        var account = await DeclareAndApproveAsync("VCB", "0123456789", "Nguyen Van Duc");
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = Guid.NewGuid(); // không phải chủ tài khoản, chỉ có phạm vi Self

        var outside = await _app.Send(new GetChangeRequestBankAccountQuery(account.ChangeRequestId));
        var missing = await _app.Send(new GetChangeRequestBankAccountQuery(Guid.NewGuid()));

        Assert.Equal((ErrorType.NotFound, ErrorType.NotFound), (outside.Error.Type, missing.Error.Type));
        Assert.Equal(outside.Error.Code, missing.Error.Code); // không lộ việc hồ sơ có tồn tại
        var logged = Assert.Single(_app.Denied.OutOfScope);
        Assert.Equal(("Employee_Change_Request", account.ChangeRequestId), (logged.Resource, logged.ResourceId));
    }

    [Fact]
    public async Task B8_account_number_is_masked_without_bank_account_permission()
    {
        await SeedAsync();
        var account = await DeclareAndApproveAsync("VCB", "0123456789", "Nguyen Van Duc");
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.BankAccount);
        var masked = Assert.Single((await _app.Send(new ListEmployeeBankAccountsQuery(_employee))).Value);
        Assert.Equal(("••••6789", true), (masked.Number, masked.Masked));
        Assert.Equal("••••6789", (await _app.Send(new GetChangeRequestBankAccountQuery(account.ChangeRequestId))).Value.Number);
        _app.Permissions.Denied.Clear();
        Assert.Equal("0123456789", Assert.Single((await _app.Send(new ListEmployeeBankAccountsQuery(_employee))).Value).Number);
        _app.User.UserId = _employeeUser; // chủ tài khoản luôn thấy đủ số của mình
        Assert.Equal("0123456789", Assert.Single((await _app.Send(new GetMyBankAccountsQuery())).Value).Number);
    }

    [Fact]
    public void State_machine_blocks_reactivating_an_inactive_account()
    {
        var account = EmployeeBankAccount.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "VCB", "0123456789", "A", "A",
            new BankNameCheck(EmployeeBankAccountNameCheck.Not_Checked, null));
        var at = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        account.Activate(at);
        account.Deactivate(at);
        Assert.Throws<DomainException>(() => account.Activate(at));
        Assert.Throws<DomainException>(() => account.Cancel());
    }

    [Fact]
    public void G9_inquiry_outcomes_map_to_name_check()
    {
        Assert.Equal(EmployeeBankAccountNameCheck.Matched,
            BankAccountHandlers.FromInquiry(new BankNameInquiry(BankInquiryOutcome.Found, "nguyễn văn đức"), "NGUYEN VAN DUC").Result);
        Assert.Equal(EmployeeBankAccountNameCheck.Not_Found, BankAccountHandlers.FromInquiry(new BankNameInquiry(BankInquiryOutcome.NotFound), "A").Result);
        Assert.Equal(EmployeeBankAccountNameCheck.Not_Checked, BankAccountHandlers.FromInquiry(new BankNameInquiry(BankInquiryOutcome.Found), "A").Result);
        Assert.Equal(EmployeeBankAccountNameCheck.Not_Checked, BankAccountHandlers.FromInquiry(new BankNameInquiry(BankInquiryOutcome.NotConfigured), "A").Result);
    }

    public void Dispose() => _app.Dispose();
}
