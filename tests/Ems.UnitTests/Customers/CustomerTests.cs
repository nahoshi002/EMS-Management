using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Application;
using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Application.Opportunities;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Application.Reports;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Finance.Domain;
using Ems.Modules.Purchase.Application;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Customers;

/// <summary>CRM FR-CRM-001..008, UAT-107..114, CL11, ERD16 qua pipeline thật; nối PUR (đối tác), FIN (công nợ), DOC (hợp đồng), EML (email). Đồng hồ 10/11/2026.</summary>
public sealed class CustomerTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _owner, _other, _ownerEmployee, _otherEmployee;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _author = _app.User.UserId;
        // Người phụ trách chọn theo nhân viên có tài khoản (chốt 2026-11-13).
        _ownerEmployee = (await _app.Send(new CreateEmployeeCommand("CS01", "Nhân viên CSKH 1", null, null, null, null, null))).Value.Id;
        _otherEmployee = (await _app.Send(new CreateEmployeeCommand("CS02", "Nhân viên CSKH 2", null, null, null, null, null))).Value.Id;
        _owner = (await _app.Send(new CreateUserCommand("cskh01", "Employee", _ownerEmployee, null))).Value.Id;
        _other = (await _app.Send(new CreateUserCommand("cskh02", "Employee", _otherEmployee, null))).Value.Id;
    }

    private Task<Result<CustomerDetailDto>> CreateAsync(string code, string? tax = null, string? email = null, bool confirm = false, string? segment = "Doanh_Nghiep",
        Guid? owner = null) =>
        _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest(code, $"Công ty {code}", "Organization", tax, email), owner ?? _ownerEmployee, segment, confirm));

    private async Task<CustomerDetailDto> ActiveAsync(string code, string? tax = null, string? segment = "Doanh_Nghiep")
    {
        var created = await CreateAsync(code, tax, segment: segment);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        await _app.ApproveAsync("Customer", created.Value.Customer.Id);
        return await GetAsync(created.Value.Customer.Id);
    }

    private async Task<CustomerDetailDto> GetAsync(Guid id) => (await _app.Send(new GetCustomerQuery(id))).Value;

    private async Task<ContactDto> ContactAsync(Guid customer, string name, string? email, string? phone = null) =>
        (await _app.Send(new CreateContactCommand(customer, name, email, phone, false))).Value;

    // ---- FR-CRM-002 đối tác dùng chung (UAT-108), API-CRM-05 vòng đời ----

    [Fact]
    public async Task UAT108_supplier_partner_takes_a_single_customer_role_and_customer_runs_only_after_approval()
    {
        await SeedAsync();
        var supplier = (await _app.Send(new CreatePartnerCommand("NCC01", "Công ty Thiết bị A", "Organization", "0101", "a@ncc.vn"))).Value;

        var customer = (await _app.Send(new CreateCustomerCommand(supplier.Id, null, _ownerEmployee, "Benh_Vien", false))).Value;
        Assert.Equal("Draft", customer.Customer.Status);
        Assert.Equal(("NCC01", "0101"), (customer.Partner.Code, customer.Partner.TaxNumber)); // thông tin tổ chức dùng chung
        Assert.Equal("CRM_CUSTOMER_EXISTS", (await _app.Send(new CreateCustomerCommand(supplier.Id, null, _ownerEmployee, null, true))).Error.Code);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCustomerCommand(supplier.Id,
            new NewPartnerRequest("X", "X", "Organization", null, null), _ownerEmployee, null, false))).Error.Type);

        // Nháp: chưa ghi cơ hội/tương tác; duyệt SYS → Active.
        Assert.Equal("CRM_CUSTOMER_NOT_ACTIVE", (await _app.Send(new CreateOpportunityCommand(customer.Customer.Id, "Gói bảo trì", "Tiep_Can", 100, null,
            null))).Error.Code);
        await _app.ApproveAsync("Customer", customer.Customer.Id);
        var active = await GetAsync(customer.Customer.Id);
        Assert.Equal("Active", active.Customer.Status);

        var stopped = await _app.Send(new SetCustomerActiveCommand(active.Customer.Id, V(active.RowVersion), false, "Ngừng hợp tác"));
        Assert.Equal("Inactive", stopped.Value.Customer.Status);
        Assert.Equal("CRM_CUSTOMER_NOT_ACTIVE", (await _app.Send(new RecordInteractionCommand(active.Customer.Id, null, "Call", _app.Clock.Now, "Gọi",
            null))).Error.Code);
        // Đối tác vẫn là nhà cung cấp, không bị ảnh hưởng.
        Assert.Equal("Active", (await _app.Send(new GetPartnerQuery(supplier.Id))).Value.Status);
    }

    // ---- FR-CRM-001 trùng và hợp nhất (UAT-107) ----

    [Fact]
    public async Task UAT107_duplicates_warn_before_create_and_merge_needs_its_own_permission()
    {
        await SeedAsync();
        var a = await ActiveAsync("KH01", tax: "0309");
        var contactA = await ContactAsync(a.Customer.Id, "Nguyễn Văn A", "a@kh01.vn", "0903 111 222");

        var warned = await CreateAsync("KH02", tax: "0309");
        Assert.Equal("CRM_POSSIBLE_DUPLICATE", warned.Error.Code);
        Assert.Contains(warned.Error.FieldErrors!["duplicates"], d => d.Contains("KH01") && d.Contains("Tax_Number"));
        var duplicates = (await _app.Send(new FindDuplicatesQuery(null, "A@KH01.VN", "0903-111-222"))).Value;
        Assert.Equal(["Contact_Email", "Contact_Phone"], duplicates.Select(d => d.Reason).Order());

        var b = (await CreateAsync("KH02", tax: "0309", confirm: true)).Value;
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(l => l.ResourceType == "Customer" && l.Action == "Create_Despite_Duplicate"
                                                                && l.ResourceId == b.Customer.Id)));
        Assert.Equal("CRM_POSSIBLE_DUPLICATE", (await _app.Send(new CreateContactCommand(b.Customer.Id, "A trùng", "a@kh01.vn", null, false))).Error.Code);
        await _app.ApproveAsync("Customer", b.Customer.Id);
        var contactB = await ContactAsync(b.Customer.Id, "Trần B", "b@kh02.vn");
        var opportunity = (await _app.Send(new CreateOpportunityCommand(b.Customer.Id, "Hợp đồng năm", "Tiep_Can", 50_000_000, 30, null))).Value;
        await _app.Send(new RecordInteractionCommand(b.Customer.Id, contactB.Id, "Call", _app.Clock.Now.AddHours(-1), "Hẹn gặp", null));

        var survivor = await GetAsync(a.Customer.Id);
        _app.Permissions.Denied.Add(CustomerPermissions.CustomerMerge);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new MergeCustomerCommand(a.Customer.Id, V(survivor.RowVersion), b.Customer.Id, "Trùng MST")))
            .Error.Type);
        _app.Permissions.Denied.Clear();

        var merged = (await _app.Send(new MergeCustomerCommand(a.Customer.Id, V(survivor.RowVersion), b.Customer.Id, "Trùng mã số thuế"))).Value;
        Assert.Equal(["Nguyễn Văn A", "Trần B"], merged.Contacts.Select(c => c.Name).Order());
        Assert.Equal(1, merged.OpenOpportunities);
        Assert.Equal(a.Customer.Id, (await _app.Send(new GetOpportunityQuery(opportunity.Opportunity.Id))).Value.Opportunity.CustomerId);
        Assert.Single((await _app.Send(new ListInteractionsQuery(a.Customer.Id, null, null))).Value);
        Assert.Equal("Merged", (await GetAsync(b.Customer.Id)).Customer.Status);
        Assert.DoesNotContain((await _app.Send(new ListCustomersQuery(new PageRequest(), null, null, null))).Value.Items, c => c.Customer.Id == b.Customer.Id);
        var survivorRow = Assert.Single((await _app.Send(new ListCustomersQuery(new PageRequest(), null, null, null))).Value.Items, c => c.Customer.Id == a.Customer.Id);
        Assert.Equal((a.Partner.Code, a.Partner.Name), (survivorRow.PartnerCode, survivorRow.PartnerName)); // API-CRM-01 kèm mã/tên đối tác
        var again = await GetAsync(a.Customer.Id);
        Assert.Equal("CRM_CUSTOMER_MERGED", (await _app.Send(new MergeCustomerCommand(a.Customer.Id, V(again.RowVersion), b.Customer.Id, "Lần 2")))
            .Error.Code);
        Assert.Equal(contactA.Id, merged.Contacts.Single(c => c.Name == "Nguyễn Văn A").Id);
    }

    // ---- FR-CRM-003 tương tác và FR-CRM-007 chăm sóc (UAT-109, UAT-113) ----

    [Fact]
    public async Task UAT109_UAT113_interaction_has_owner_time_next_action_and_care_task_records_feedback()
    {
        await SeedAsync();
        var customer = await ActiveAsync("KH10");
        var contact = await ContactAsync(customer.Customer.Id, "Lê C", "c@kh10.vn");
        var outsider = await ActiveAsync("KH11");
        var foreign = await ContactAsync(outsider.Customer.Id, "Ngoài", "x@kh11.vn");
        var id = customer.Customer.Id;

        Assert.Equal(ErrorType.Validation, (await _app.Send(new RecordInteractionCommand(id, null, "Call", _app.Clock.Now.AddHours(1), "x", null))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new RecordInteractionCommand(id, foreign.Id, "Call", _app.Clock.Now, "x", null))).Error.Type);
        var due = _app.Clock.Now.AddDays(3);
        var recorded = (await _app.Send(new RecordInteractionCommand(id, contact.Id, "Meeting", _app.Clock.Now.AddHours(-2), "Khách cần báo giá",
            new NextActionRequest("Gửi báo giá", _otherEmployee, due)))).Value;
        Assert.Equal(_author, recorded.HostUserId); // chủ trì = người ghi
        Assert.Equal((_other, due, "Open"), (recorded.NextAction!.OwnerUserId, recorded.NextAction.DueAt, recorded.NextAction.Status));
        Assert.Equal(recorded.Interaction.Id, recorded.NextAction.InteractionId);

        // Lịch chăm sóc của người chịu trách nhiệm.
        _app.User.UserId = _other;
        var mine = (await _app.Send(new ListCareTasksQuery(null, null, null, null))).Value;
        Assert.Equal("Gửi báo giá", Assert.Single(mine).Task.Title);
        // Chọn người theo nhân viên (chốt 2026-11-13): hiển thị "mã – tên"; nhân viên chưa có tài khoản → lỗi trường.
        Assert.Equal(("CS02 – Nhân viên CSKH 2", _otherEmployee), (mine[0].OwnerName, mine[0].OwnerEmployeeId));
        _app.User.UserId = _author;
        var noAccount = (await _app.Send(new CreateEmployeeCommand("CS09", "Chưa có tài khoản", null, null, null, null, null))).Value.Id;
        Assert.Equal("ownerEmployeeId", (await _app.Send(new CreateCareTaskCommand(id, "Gọi", noAccount, due))).Error.FieldErrors!.Keys.Single());
        var detail = await GetAsync(id);
        Assert.Equal(("CS01 – Nhân viên CSKH 1", _ownerEmployee), (detail.OwnerName, detail.OwnerEmployeeId));
        Assert.Equal("CS01 – Nhân viên CSKH 1", (await _app.Send(new ListCustomersQuery(new PageRequest(), null, null, null))).Value.Items
            .Single(c => c.Customer.Id == id).OwnerName);
        _app.User.UserId = _other;

        // Người không chịu trách nhiệm, không có quyền cập nhật hồ sơ → không ghi kết quả.
        _app.User.UserId = _owner;
        _app.Permissions.Denied.Add(CustomerPermissions.CustomerUpdate);
        Assert.Equal("CRM_NOT_CARE_TASK_OWNER", (await _app.Send(new CompleteCareTaskCommand(mine[0].Task.Id, V(mine[0].RowVersion), contact.Id, "Email",
            _app.Clock.Now, "Đã gửi", null))).Error.Code);
        _app.Permissions.Denied.Clear();

        _app.User.UserId = _other;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CompleteCareTaskCommand(mine[0].Task.Id, V(mine[0].RowVersion), contact.Id, "Survey",
            _app.Clock.Now, " ", null))).Error.Type);
        var done = (await _app.Send(new CompleteCareTaskCommand(mine[0].Task.Id, V(mine[0].RowVersion), contact.Id, "Survey", _app.Clock.Now,
            "Hài lòng 4/5", null))).Value;
        Assert.Equal("Survey", done.Interaction.Type);
        var task = await _app.Crm(db => db.CustomerCareTasks.SingleAsync(t => t.Id == mine[0].Task.Id));
        Assert.Equal((CustomerCareTaskStatus.Done, done.Interaction.Id), (task.Status, task.ResultInteractionId));
        Assert.Equal("CRM_CARE_TASK_NOT_OPEN", (await _app.Send(new CancelCareTaskCommand(task.Id, task.RowVersion, "x"))).Error.Code);
        _app.User.UserId = _author;
        var history = (await _app.Send(new ListInteractionsQuery(id, null, null))).Value;
        Assert.Equal(["Meeting", "Survey"], history.Select(h => h.Interaction.Type).Order());
        Assert.Equal(new HashSet<Guid?> { _author, _other }, history.Select(h => h.HostUserId).ToHashSet()); // mỗi tương tác có chủ trì
    }

    // ---- FR-CRM-004 cơ hội (UAT-110) ----

    [Fact]
    public async Task UAT110_opportunity_stages_from_config_close_reason_and_expected_value_is_not_revenue()
    {
        await SeedAsync();
        var customer = await ActiveAsync("KH20");
        Assert.True((await _app.Send(new CreateOpportunityCommand(customer.Customer.Id, "X", "Ky_Hop_Dong", 1, null, null))).Error.FieldErrors!
            .ContainsKey("stage"));
        var opportunity = (await _app.Send(new CreateOpportunityCommand(customer.Customer.Id, "Cung cấp vật tư", "tiep_can", 200_000_000, 40,
            new DateOnly(2026, 12, 31)))).Value;
        Assert.Equal("Tiep_Can", opportunity.Opportunity.Stage); // đúng cách viết của danh mục
        var moved = (await _app.Send(new UpdateOpportunityCommand(opportunity.Opportunity.Id, V(opportunity.RowVersion), "Cung cấp vật tư", "Bao_Gia",
            200_000_000, 60, new DateOnly(2026, 12, 31)))).Value;
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(l => l.ResourceType == "Opportunity" && l.Action == "Change_Stage")));

        Assert.Equal(ErrorType.Validation, (await _app.Send(new CloseOpportunityCommand(moved.Opportunity.Id, V(moved.RowVersion), "Lost", " "))).Error.Type);
        var lost = (await _app.Send(new CloseOpportunityCommand(moved.Opportunity.Id, V(moved.RowVersion), "Lost", "Giá cao hơn đối thủ"))).Value;
        Assert.Equal(("Lost", "Giá cao hơn đối thủ"), (lost.Opportunity.Status, lost.CloseReason));
        Assert.Equal("CRM_OPPORTUNITY_CLOSED", (await _app.Send(new UpdateOpportunityCommand(lost.Opportunity.Id, V(lost.RowVersion), "X", "Bao_Gia", 1, null,
            null))).Error.Code);

        var open = (await _app.Send(new CreateOpportunityCommand(customer.Customer.Id, "Bảo trì", "Dam_Phan", 100_000_000, 50, null))).Value;
        var report = (await _app.Send(new GetCustomerReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null, null))).Value;
        Assert.Equal((1, 100_000_000m, 50_000_000m, 1), (report.OpenOpportunities, report.OpenExpectedAmount, report.WeightedExpectedAmount,
            report.LostOpportunities));
        Assert.Equal(0, report.WonOpportunities);
        Assert.Contains("không phải doanh thu", report.AmountNote);
        Assert.Equal(1, report.OpportunitiesByStage["Dam_Phan"]);
        Assert.NotNull(open);
    }

    // ---- FR-CRM-005 hợp đồng và công nợ (UAT-111) ----

    [Fact]
    public async Task UAT111_receivables_only_for_finance_viewers_and_contracts_from_doc()
    {
        await SeedAsync();
        var customer = await ActiveAsync("KH30");
        var partnerId = customer.Partner.Id;
        await _app.Fin(async db =>
        {
            var debt = Debt.Create(_app.User.CompanyId, partnerId, "Finance_Request", Guid.NewGuid(), DebtType.Receivable, 10_000_000, "VND",
                new DateOnly(2026, 12, 1));
            db.Debts.Add(debt);
            db.DebtSettlements.Add(DebtSettlement.Create(_app.User.CompanyId, debt.Id, Guid.NewGuid(), 4_000_000));
            db.Debts.Add(Debt.Create(_app.User.CompanyId, partnerId, "Finance_Request", Guid.NewGuid(), DebtType.Payable, 99, "VND", new DateOnly(2026, 12, 1)));
            return await db.SaveChangesAsync();
        });
        var contract = (await _app.Send(new CreateDocumentCommand("HD-KH30", "Hợp đồng dịch vụ", "Hop_Dong", "Noi_Bo"))).Value;
        Assert.True((await _app.Send(new CreateDocumentLinkCommand(contract.Id, "Customer", customer.Customer.Id, "Theo_Nguon"))).IsSuccess);

        var withFinance = await GetAsync(customer.Customer.Id);
        var receivable = Assert.Single(withFinance.Receivables!); // chỉ phải thu, không gồm phải trả
        Assert.Equal((10_000_000m, 4_000_000m, 6_000_000m), (receivable.Amount, receivable.SettledAmount, receivable.Balance));
        Assert.Equal("HD-KH30", Assert.Single(withFinance.Contracts).Code);

        _app.Permissions.Denied.Add("FIN.Debt.Read");
        var without = await GetAsync(customer.Customer.Id);
        Assert.Null(without.Receivables);
        Assert.Single(without.Contracts);
        var report = (await _app.Send(new GetCustomerReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null, null))).Value;
        Assert.Null(report.CollectedFromFinance);
        _app.Permissions.Denied.Clear();
        var reportWith = (await _app.Send(new GetCustomerReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null, null))).Value;
        Assert.Equal(new CurrencyAmountDto("VND", 4_000_000), Assert.Single(reportWith.CollectedFromFinance!));
    }

    // ---- FR-CRM-006 email (UAT-112) ----

    [Fact]
    public async Task UAT112_email_to_customer_contacts_goes_through_eml_and_is_logged_on_the_customer_once()
    {
        await SeedAsync();
        var customer = await ActiveAsync("KH40", segment: "Benh_Vien");
        var contact = await ContactAsync(customer.Customer.Id, "Phạm D", "d@kh40.vn");
        await ContactAsync(customer.Customer.Id, "Không email", null);
        var campaign = (await _app.Send(new CreateEmailCampaignCommand(null, "Thư ngỏ {{Customer_Name}}", "<p>Kính gửi {{Contact_Name}}</p>"))).Value;

        var added = (await _app.Send(new AddEmailRecipientsCommand(campaign.Id, null, null, null, null, null, null, "Benh_Vien"))).Value;
        var recipient = Assert.Single(added.Recipients); // chỉ người liên hệ có email
        Assert.Equal((contact.Id, "d@kh40.vn"), (recipient.ContactId, recipient.Address));
        Assert.Equal("CONTACT_REFERENCE_NOT_FOUND", (await _app.Send(new AddEmailRecipientsCommand(campaign.Id, null, null, null, null, [Guid.NewGuid()])))
            .Error.Code);

        var current = (await _app.Send(new GetEmailCampaignQuery(campaign.Id))).Value.Campaign;
        Assert.True((await _app.Send(new FreezeEmailCampaignCommand(campaign.Id, V(current.RowVersion)))).IsSuccess);
        await _app.ApproveAsync("Email_Campaign", campaign.Id);
        current = (await _app.Send(new GetEmailCampaignQuery(campaign.Id))).Value.Campaign;
        Assert.True((await _app.Send(new ScheduleEmailCampaignCommand(campaign.Id, V(current.RowVersion), null))).IsSuccess);
        await _app.RunEmailOutboxAsync();
        var sent = Assert.Single(_app.Email.Sent);
        Assert.Contains("Kính gửi Phạm D", sent.HtmlBody);

        Assert.Equal(1, await _app.RunContactEmailOutboxAsync());
        var interaction = Assert.Single((await _app.Send(new ListInteractionsQuery(customer.Customer.Id, null, null))).Value).Interaction;
        Assert.Equal(("Email", contact.Id), (interaction.Type, interaction.ContactId));
        Assert.NotNull(interaction.EmailMessageId);
        // Outbox giao lại: không ghi trùng.
        await _app.WithScope(async sp =>
        {
            foreach (var listener in sp.GetServices<IContactEmailListener>())
                await listener.OnAcceptedAsync(new ContactEmailAccepted(interaction.EmailMessageId!.Value, contact.Id, "x", _app.Clock.Now));
            return 0;
        });
        Assert.Single((await _app.Send(new ListInteractionsQuery(customer.Customer.Id, null, null))).Value);
    }

    // ---- FR-CRM-008 báo cáo (UAT-114) và phạm vi ----

    [Fact]
    public async Task UAT114_report_states_period_and_customer_basis()
    {
        await SeedAsync();
        var a = await ActiveAsync("KH50", segment: "Benh_Vien");
        await ActiveAsync("KH51", segment: "Doanh_Nghiep");
        await CreateAsync("KH52"); // nháp: không tính
        await _app.Send(new RecordInteractionCommand(a.Customer.Id, null, "Call", _app.Clock.Now.AddHours(-1), "Hỏi thăm", null));
        await _app.Send(new CreateCareTaskCommand(a.Customer.Id, "Gọi lại", _ownerEmployee, _app.Clock.Now.AddDays(-1))); // quá hạn

        var report = (await _app.Send(new GetCustomerReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null, null))).Value;
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), _app.Clock.Now), (report.From, report.To, report.GeneratedAt));
        Assert.Contains("không gồm nháp", report.CustomerBasis);
        Assert.Equal((2, 2, 2), (report.CustomersInBasis, report.NewCustomers, report.ActiveCustomers));
        Assert.Equal((1, 1), (report.Interactions, report.InteractionsByType["Call"]));
        Assert.Equal((1, 0, 1), (report.CareTasksDue, report.CareTasksDoneOnTime, report.CareTasksOverdue));

        var segment = (await _app.Send(new GetCustomerReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), "Doanh_Nghiep", null))).Value;
        Assert.Equal(1, segment.CustomersInBasis);
        Assert.Contains("Doanh_Nghiep", segment.CustomerBasis);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new GetCustomerReportQuery(new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 1), null, null)))
            .Error.Type);
    }

    [Fact]
    public async Task Scope_self_sees_owned_or_assigned_customers_and_admin_has_no_crm()
    {
        await SeedAsync();
        var mine = await ActiveAsync("KH60");
        var assigned = await ActiveAsync("KH61");
        var hidden = (await CreateAsync("KH62", owner: _otherEmployee)).Value;
        await _app.Send(new CreateCareTaskCommand(assigned.Customer.Id, "Thăm", _otherEmployee, _app.Clock.Now.AddDays(1)));

        _app.User.UserId = _other;
        _app.Permissions.Scopes[CustomerPermissions.CustomerRead] = [new PermissionScope(ScopeTypes.Self, null)];
        var visible = (await _app.Send(new ListCustomersQuery(new PageRequest(), null, null, null))).Value.Items.Select(c => c.Customer.Id).ToHashSet();
        Assert.Equal(new HashSet<Guid> { assigned.Customer.Id, hidden.Customer.Id }, visible);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetCustomerQuery(mine.Customer.Id))).Error.Type);

        _app.Permissions.Scopes[CustomerPermissions.CustomerCreate] = [new PermissionScope(ScopeTypes.Self, null)];
        Assert.Equal("EMPLOYEE_REFERENCE_NOT_FOUND", (await CreateAsync("KH63", owner: _ownerEmployee)).Error.Code); // ngoài phạm vi Self

        _app.Permissions.AllowAll = false;
        _app.Permissions.Scopes.Clear();
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ListCustomersQuery(new PageRequest(), null, null, null))).Error.Type);
    }

    public void Dispose() => _app.Dispose();
}
