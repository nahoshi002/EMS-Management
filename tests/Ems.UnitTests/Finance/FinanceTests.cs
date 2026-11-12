using System.Text;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Finance.Application;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Application.Payments;
using Ems.Modules.Finance.Application.Requests;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Purchase.Application;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Finance;

/// <summary>FIN FR-FIN-001..008, BR-FIN-01/02, UAT-X-017 qua pipeline thật. Ngân sách 2026 (đồng hồ test 10/11/2026), khoản mục VPP = 100.</summary>
public sealed class FinanceTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _unit, _employee, _partner;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _unit = (await _app.Send(new CreateDepartmentCommand("KTC", "Phòng Tài chính", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn An", null, null, null, null, null))).Value.Id;
        _partner = (await _app.Send(new CreatePartnerCommand("NCC01", "Công ty Vật tư A", "Supplier", "0101", null))).Value.Id;
    }

    private async Task<BudgetDetailDto> ActiveBudgetAsync(decimal amount = 100, string currency = "VND")
    {
        var budget = (await _app.Send(new CreateBudgetCommand("NS2026", _unit, null, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), currency,
            [new BudgetLineInput("VPP", amount, 0), new BudgetLineInput("DAOTAO", 50, 0)]))).Value;
        await _app.ApproveAsync("Budget", budget.Budget.Id);
        return (await _app.Send(new GetBudgetQuery(budget.Budget.Id))).Value;
    }

    private static Guid Line(BudgetDetailDto budget, string category = "VPP") => budget.Lines.Single(l => l.CategoryCode == category).Id;

    private async Task<BudgetLineFigureDto> Figures(Guid budgetId, string category = "VPP") =>
        (await _app.Send(new GetBudgetQuery(budgetId))).Value.Lines.Single(l => l.CategoryCode == category);

    private Task<Result<FinanceRequestDetailDto>> RequestAsync(string type, decimal amount, Guid? line = null, Guid? partner = null, Guid? employee = null,
        string currency = "VND", DateOnly? due = null, string? overrideReason = null) =>
        _app.Send(new CreateFinanceRequestCommand(type, employee, partner, amount, currency, due, line, overrideReason));

    private async Task<FinanceRequestDetailDto> ApprovedAsync(Result<FinanceRequestDetailDto> created)
    {
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        await _app.ApproveAsync("Finance_Request", created.Value.Request.Id);
        return (await _app.Send(new GetFinanceRequestQuery(created.Value.Request.Id))).Value;
    }

    private Task<Result<PaymentDetailDto>> PayAsync(Guid request, decimal amount, string reference, string currency = "VND", string? overrideReason = null) =>
        _app.Send(new RecordPaymentCommand(request, reference, amount, currency, _app.Clock.GetUtcNow(), overrideReason));

    private Task RejectAsync(string type, Guid id) => _app.WithScope(async sp =>
    {
        var provider = sp.GetServices<IWorkflowResourceProvider>().Single(p => p.ResourceType == type);
        var snapshot = await provider.GetSnapshotAsync(id);
        await sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == type)
            .ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), type, id, snapshot.Value.Version, WorkflowOutcome.Rejected));
        return 0;
    });

    // ---- Ngân sách ----

    [Fact]
    public async Task FR_FIN_001_adjustment_is_a_new_approved_version_and_report_separates_original_and_adjustment()
    {
        await SeedAsync();
        var v1 = await ActiveBudgetAsync();
        Assert.Equal("Active", v1.Budget.Status);
        Assert.Equal("FIN_BUDGET_NOT_DRAFT", (await _app.Send(new UpdateBudgetCommand(v1.Budget.Id, V(v1.RowVersion), _unit, new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31), "VND", [new BudgetLineInput("VPP", 999, 0)]))).Error.Code);
        var held = await RequestAsync("Payment_Request", 30, Line(v1), partner: _partner);

        var v2 = (await _app.Send(new ReviseBudgetCommand(v1.Budget.Id))).Value;
        Assert.Equal((2, "Draft"), (v2.Budget.VersionNumber, v2.Budget.Status));
        Assert.Equal("FIN_REVISION_OPEN", (await _app.Send(new ReviseBudgetCommand(v1.Budget.Id))).Error.Code);
        Assert.Equal("FIN_REVISION_HEADER_FIXED", (await _app.Send(new UpdateBudgetCommand(v2.Budget.Id, V(v2.RowVersion), _unit, new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31), "VND", [new BudgetLineInput("VPP", 150, 0)]))).Error.Code); // không sửa số duyệt gốc
        var edited = (await _app.Send(new UpdateBudgetCommand(v2.Budget.Id, V(v2.RowVersion), _unit, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "VND", [new BudgetLineInput("VPP", 100, 20), new BudgetLineInput("CNTT", 0, 40)]))).Value;
        Assert.Equal(40m, edited.Lines.Single(l => l.CategoryCode == "CNTT").AdjustmentAmount); // khoản mục mới: gốc 0, điều chỉnh 40

        await _app.ApproveAsync("Budget", v2.Budget.Id);
        Assert.Equal("Superseded", (await _app.Send(new GetBudgetQuery(v1.Budget.Id))).Value.Budget.Status);
        var report = (await _app.Send(new GetBudgetReportQuery(null))).Value;
        var vpp = report.Rows.Single(r => r.CategoryCode == "VPP");
        Assert.Equal((2, 100m, 20m, 120m, 30m, 90m), (vpp.VersionNumber, vpp.ApprovedAmount, vpp.AdjustmentAmount, vpp.TotalAmount, vpp.CommittedAmount,
            vpp.AvailableAmount)); // cam kết chuyển sang bản mới
        Assert.Equal(held.Value.Request.Id, vpp.Sources.Single().SourceId); // truy về chứng từ gốc (FR-FIN-008)
        Assert.NotEmpty(report.CountedStatuses);
        Assert.Contains("CNTT", Encoding.UTF8.GetString(BudgetReportCsv.Write(report)));
    }

    [Fact]
    public async Task BR_FIN_01_revision_below_committed_cannot_be_approved()
    {
        await SeedAsync();
        var v1 = await ActiveBudgetAsync();
        await RequestAsync("Payment_Request", 80, Line(v1), partner: _partner);
        var v2 = (await _app.Send(new ReviseBudgetCommand(v1.Budget.Id))).Value;
        await _app.Send(new UpdateBudgetCommand(v2.Budget.Id, V(v2.RowVersion), null, default, default, "VND", [new BudgetLineInput("VPP", 100, -30)]));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _app.ApproveAsync("Budget", v2.Budget.Id));
        Assert.Contains("FIN_BUDGET_BELOW_COMMITTED", ex.Message);
    }

    [Fact]
    public async Task FR_FIN_001_project_budget_needs_existing_project_and_currency_must_be_iso_code()
    {
        await SeedAsync();
        // Có PRJ: Project_ID phải là dự án có thật (đang thực hiện – xem ProjectTests.UAT093).
        Assert.Equal("PROJECT_REFERENCE_NOT_FOUND", (await _app.Send(new CreateBudgetCommand("X", null, Guid.NewGuid(), new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31), "VND", [new BudgetLineInput("A", 1, 0)]))).Error.Code);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateBudgetCommand("X", null, null, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "vn",
            [new BudgetLineInput("A", 1, 0)]))).Error.Type);
    }

    // ---- Giữ ngân sách ----

    [Fact]
    public async Task FR_FIN_002_reservation_blocks_spending_beyond_available_and_rejection_releases_it()
    {
        await SeedAsync();
        var budget = await ActiveBudgetAsync();
        var first = await RequestAsync("Payment_Request", 80, Line(budget), partner: _partner);
        Assert.True(first.IsSuccess);
        Assert.Equal((80m, 20m), ((await Figures(budget.Budget.Id)).CommittedAmount, (await Figures(budget.Budget.Id)).AvailableAmount));

        Assert.Equal("FIN_BUDGET_INSUFFICIENT", (await RequestAsync("Payment_Request", 30, Line(budget), employee: _employee)).Error.Code);
        Assert.Equal("FIN_BUDGET_INSUFFICIENT", (await _app.Send(new UpdateFinanceRequestCommand(first.Value.Request.Id, V(first.Value.RowVersion), null,
            _partner, 101, "VND", null))).Error.Code); // sửa nháp kiểm tra lại (trừ phần của chính nó)
        Assert.Equal("FIN_CURRENCY_MISMATCH", (await RequestAsync("Payment_Request", 5, Line(budget), employee: _employee, currency: "USD")).Error.Code);
        Assert.Equal(ErrorType.Validation, (await RequestAsync("Receipt_Request", 5, Line(budget), partner: _partner)).Error.Type); // khoản thu không giữ ngân sách

        await RejectAsync("Finance_Request", first.Value.Request.Id);
        var rejected = (await _app.Send(new GetFinanceRequestQuery(first.Value.Request.Id))).Value;
        Assert.Equal(("Rejected", "Cancelled"), (rejected.Request.Status, rejected.Reservation!.Status));
        Assert.Equal(100m, (await Figures(budget.Budget.Id)).AvailableAmount);
    }

    [Fact]
    public async Task UAT_X_017_two_concurrent_reservations_cannot_both_spend_the_remaining_budget()
    {
        await SeedAsync();
        var budget = await ActiveBudgetAsync();
        var line = Line(budget);
        // Hai lệnh cùng đọc khả dụng 100 trước khi lệnh kia ghi, mỗi lệnh 80: lệnh giữ ghi đè Row_Version của dòng khoản mục, nên trên SQL Server
        // lệnh ghi sau bị DbUpdateConcurrencyException → 409 (kiểm tra thật trong chạy thử LocalDB; EF InMemory không sinh rowversion).
        await using var a = _app.CreateScope();
        await using var b = _app.CreateScope();
        Assert.True((await Reserve(a.ServiceProvider)).IsSuccess && (await Reserve(b.ServiceProvider)).IsSuccess);
        var dbA = (DbContext)a.ServiceProvider.GetRequiredService<IFinanceDbContext>();
        var lockedLine = dbA.ChangeTracker.Entries<BudgetLine>().Single();
        Assert.Equal(EntityState.Modified, lockedLine.State);
        Assert.True(lockedLine.Property(l => l.RowVersion).Metadata.IsConcurrencyToken);

        await dbA.SaveChangesAsync();
        Assert.Equal("FIN_BUDGET_INSUFFICIENT", (await Reserve(b.ServiceProvider)).Error.Code); // đọc lại sau khi lệnh kia ghi
        Assert.Equal(80m, (await Figures(budget.Budget.Id)).CommittedAmount); // không cam kết tổng 160

        Task<Result<BudgetReservation>> Reserve(IServiceProvider sp) => sp.GetRequiredService<BudgetLedger>()
            .ReserveAsync(_app.User.CompanyId, line, "Test_Source", Guid.NewGuid(), 80, "VND", default);
    }

    // ---- Thu chi, công nợ ----

    [Fact]
    public async Task FR_FIN_003_approved_is_not_paid_and_partial_payments_update_debt_and_release_commitment()
    {
        await SeedAsync();
        var budget = await ActiveBudgetAsync();
        var request = await ApprovedAsync(await RequestAsync("Payment_Request", 80, Line(budget), partner: _partner, due: new DateOnly(2026, 11, 30)));
        Assert.Equal(("Approved", 0m, 80m), (request.Request.Status, request.PaidAmount, request.RemainingAmount)); // duyệt ≠ đã chuyển tiền
        var debts = (await _app.Send(new ListDebtsQuery(new(1, 20, null), _partner, null, null))).Value.Items;
        Assert.Equal(("Payable", 80m, "Open"), (debts.Single().Debt.Type, debts.Single().Balance, debts.Single().Debt.Status));

        var p1 = (await PayAsync(request.Request.Id, 30, "UNC-001")).Value;
        Assert.Equal("Out", p1.Direction);
        Assert.Equal(30m, p1.Settlements.Single().Amount);
        var after1 = (await _app.Send(new GetFinanceRequestQuery(request.Request.Id))).Value;
        Assert.Equal(("Partially_Paid", 50m, 30m), (after1.Request.Status, after1.RemainingAmount, after1.Reservation!.ReleasedAmount));
        var figures = await Figures(budget.Budget.Id);
        Assert.Equal((50m, 30m, 20m), (figures.CommittedAmount, figures.ActualAmount, figures.AvailableAmount)); // BR-FIN-01 không tính trùng
        Assert.Equal(("Partially_Settled", 50m),
            ((await _app.Send(new ListDebtsQuery(new(1, 20, null), _partner, null, null))).Value.Items.Single() is var d ? (d.Debt.Status, d.Balance) : default));

        Assert.Equal("FIN_PAYMENT_EXCEEDS_REQUEST", (await PayAsync(request.Request.Id, 60, "UNC-002")).Error.Code); // BR-FIN-02
        Assert.Equal("FIN_CURRENCY_MISMATCH", (await PayAsync(request.Request.Id, 10, "UNC-002", "USD")).Error.Code);
        Assert.True((await PayAsync(request.Request.Id, 50, "UNC-002")).IsSuccess);
        var paid = (await _app.Send(new GetFinanceRequestQuery(request.Request.Id))).Value;
        Assert.Equal(("Paid", "Released"), (paid.Request.Status, paid.Reservation!.Status));
        Assert.Equal("Settled", (await _app.Send(new ListDebtsQuery(new(1, 20, null), _partner, null, null))).Value.Items.Single().Debt.Status);
        Assert.Equal(2, (await _app.Send(new ListDebtSettlementsQuery(debts.Single().Debt.Id))).Value.Count);
        Assert.Equal((0m, 80m, 20m), ((await Figures(budget.Budget.Id)) is var f ? (f.CommittedAmount, f.ActualAmount, f.AvailableAmount) : default));
        Assert.Equal("FIN_REQUEST_NOT_PAYABLE", (await PayAsync(request.Request.Id, 1, "UNC-003")).Error.Code);
    }

    [Fact]
    public async Task FR_FIN_003_draft_request_cannot_be_paid_and_cancel_releases_budget()
    {
        await SeedAsync();
        var budget = await ActiveBudgetAsync();
        var draft = (await RequestAsync("Payment_Request", 40, Line(budget), partner: _partner)).Value;
        Assert.Equal("FIN_REQUEST_NOT_PAYABLE", (await PayAsync(draft.Request.Id, 10, "X")).Error.Code);
        var cancelled = (await _app.Send(new CancelFinanceRequestCommand(draft.Request.Id, V(draft.RowVersion)))).Value;
        Assert.Equal(("Cancelled", "Cancelled"), (cancelled.Request.Status, cancelled.Reservation!.Status));
        Assert.Equal(100m, (await Figures(budget.Budget.Id)).AvailableAmount);
    }

    [Fact]
    public async Task Cancelling_unreconciled_payment_reverses_settlement_and_commitment_but_reconciled_cannot_be_cancelled()
    {
        await SeedAsync();
        var budget = await ActiveBudgetAsync();
        var request = await ApprovedAsync(await RequestAsync("Payment_Request", 80, Line(budget), partner: _partner));
        var payment = (await PayAsync(request.Request.Id, 30, "UNC-9")).Value;
        var cancelled = (await _app.Send(new CancelPaymentCommand(payment.Payment.Id, V(payment.RowVersion), "Nhập sai"))).Value;
        Assert.Equal("Cancelled", cancelled.Payment.Status);
        Assert.Equal([30m, -30m], cancelled.Settlements.Select(s => s.Amount)); // chỉ thêm, dòng âm đối ứng
        var back = (await _app.Send(new GetFinanceRequestQuery(request.Request.Id))).Value;
        Assert.Equal(("Approved", 0m, "Open"), (back.Request.Status, back.Reservation!.ReleasedAmount, back.Reservation.Status));
        Assert.Equal("Open", (await _app.Send(new ListDebtsQuery(new(1, 20, null), null, null, null))).Value.Items.Single().Debt.Status);
        Assert.Equal((80m, 0m), ((await Figures(budget.Budget.Id)) is var f ? (f.CommittedAmount, f.ActualAmount) : default));

        var second = (await PayAsync(request.Request.Id, 30, "UNC-10")).Value;
        var reconciled = (await _app.Send(new ReconcilePaymentCommand(second.Payment.Id, V(second.RowVersion)))).Value;
        Assert.Equal("Reconciled", reconciled.Payment.Status);
        Assert.Equal("FIN_PAYMENT_NOT_RECORDED", (await _app.Send(new CancelPaymentCommand(second.Payment.Id, V(reconciled.RowVersion), "x"))).Error.Code);
        Assert.Equal("FIN_REQUEST_NOT_CANCELLABLE", (await _app.Send(new CancelFinanceRequestCommand(request.Request.Id,
            V((await _app.Send(new GetFinanceRequestQuery(request.Request.Id))).Value.RowVersion)))).Error.Code);
    }

    [Fact]
    public async Task FR_FIN_005_receipt_request_with_partner_creates_receivable()
    {
        await SeedAsync();
        var receipt = await ApprovedAsync(await RequestAsync("Receipt_Request", 500, partner: _partner, due: new DateOnly(2026, 10, 1)));
        var payment = (await PayAsync(receipt.Request.Id, 200, "THU-1")).Value;
        Assert.Equal("In", payment.Direction);
        var debt = (await _app.Send(new ListDebtsQuery(new(1, 20, null), null, null, null))).Value.Items.Single();
        Assert.Equal(("Receivable", 300m, 40), (debt.Debt.Type, debt.Balance, debt.DaysOverdue)); // 01/10 → 10/11
        var aging = (await _app.Send(new GetDebtAgingQuery(null))).Value.Rows.Single();
        Assert.Equal(("Receivable", 300m, 300m), (aging.Type, aging.Days31To60, aging.Total));
    }

    // ---- Trùng (FR-FIN-006) ----

    [Fact]
    public async Task FR_FIN_006_suspected_duplicates_are_reported_before_payment_and_override_needs_reason_and_permission()
    {
        await SeedAsync();
        var first = await ApprovedAsync(await RequestAsync("Payment_Request", 70, partner: _partner));
        var duplicate = await RequestAsync("Payment_Request", 70, partner: _partner);
        Assert.Equal("FIN_DUPLICATE_SUSPECTED", duplicate.Error.Code);
        Assert.Contains(first.Request.Id.ToString(), duplicate.Error.Message);

        _app.Permissions.Denied.Add(FinancePermissions.DuplicateOverride);
        Assert.Equal("FIN_DUPLICATE_OVERRIDE_FORBIDDEN", (await RequestAsync("Payment_Request", 70, partner: _partner, overrideReason: "Hóa đơn khác")).Error.Code);
        _app.Permissions.Denied.Remove(FinancePermissions.DuplicateOverride);
        var accepted = await RequestAsync("Payment_Request", 70, partner: _partner, overrideReason: "Hóa đơn số 2 khác kỳ");
        Assert.True(accepted.IsSuccess);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Duplicate_Override" && a.ResourceId == accepted.Value.Request.Id)));

        Assert.True((await PayAsync(first.Request.Id, 30, "UNC-77")).IsSuccess);
        Assert.Equal("FIN_DUPLICATE_SUSPECTED", (await PayAsync(first.Request.Id, 30, "unc-77 ")).Error.Code);
        Assert.True((await PayAsync(first.Request.Id, 30, "UNC-77", overrideReason: "Ngân hàng dùng lại mã")).IsSuccess);
    }

    // ---- Tạm ứng (FR-FIN-004) ----

    [Fact]
    public async Task FR_FIN_004_partial_settlement_leaves_correct_receivable_or_payable()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await RequestAsync("Advance", 10, employee: _employee)).Error.Type); // thiếu hạn hoàn
        Assert.Equal(ErrorType.Validation, (await RequestAsync("Advance", 10, partner: _partner, due: new DateOnly(2026, 11, 1))).Error.Type);

        var advance = await ApprovedAsync(await RequestAsync("Advance", 10_000, employee: _employee, due: new DateOnly(2026, 11, 5)));
        await PayAsync(advance.Request.Id, 10_000, "TU-1");
        var settlement = await ApprovedAsync(await RequestAsync("Advance_Settlement", 7_000, employee: _employee));
        Assert.Equal("FIN_REQUEST_NOT_PAYABLE", (await PayAsync(settlement.Request.Id, 1, "QT-1")).Error.Code); // quyết toán không phát sinh tiền

        var balance = (await _app.Send(new GetAdvanceBalanceQuery(_employee))).Value.Single();
        Assert.Equal((10_000m, 7_000m, 3_000m, "Receivable"), (balance.AdvancesPaid, balance.SettlementsApproved, balance.Balance, balance.Position));
        Assert.Equal([advance.Request.Id], balance.OverdueAdvanceIds); // hạn hoàn 05/11 đã qua

        var refund = await ApprovedAsync(await RequestAsync("Receipt_Request", 2_000, employee: _employee));
        await PayAsync(refund.Request.Id, 2_000, "HU-1");
        Assert.Equal((1_000m, "Receivable"), ((await _app.Send(new GetAdvanceBalanceQuery(_employee))).Value.Single() is var b1 ? (b1.Balance, b1.Position) : default));

        await ApprovedAsync(await RequestAsync("Advance_Settlement", 1_500, employee: _employee));
        Assert.Equal((-500m, "Payable"), ((await _app.Send(new GetAdvanceBalanceQuery(_employee))).Value.Single() is var b2 ? (b2.Balance, b2.Position) : default));
    }

    // ---- Kế toán, báo cáo ----

    [Fact]
    public async Task FR_FIN_007_export_has_unique_reference_and_re_export_does_not_create_a_second_document()
    {
        await SeedAsync();
        var request = await ApprovedAsync(await RequestAsync("Payment_Request", 80, partner: _partner));
        var recorded = (await PayAsync(request.Request.Id, 30, "UNC-1")).Value;
        var other = (await PayAsync(request.Request.Id, 20, "UNC-2")).Value;
        await _app.Send(new ReconcilePaymentCommand(recorded.Payment.Id, V(recorded.RowVersion)));

        var first = (await _app.Send(new ExportAccountingCommand())).Value;
        var csv = Encoding.UTF8.GetString(first.Content);
        Assert.Equal(1, first.Exported);
        Assert.Contains($"EMS-PAY-{recorded.Payment.Id:N}", csv);
        Assert.Contains("NCC01", csv);
        Assert.DoesNotContain(other.Payment.Id.ToString(), csv); // chưa đối soát không xuất

        var again = (await _app.Send(new ExportAccountingCommand())).Value;
        Assert.Equal(0, again.Exported);
        Assert.Equal(1, await _app.Sys(db => db.IntegrationMessages.CountAsync(m => m.SystemCode == PaymentHandlers.AccountingSystem)));
    }

    [Fact]
    public async Task FR_FIN_008_cash_flow_separates_actual_and_planned_per_currency()
    {
        await SeedAsync();
        var spend = await ApprovedAsync(await RequestAsync("Payment_Request", 80, partner: _partner));
        await PayAsync(spend.Request.Id, 30, "C-1");
        var receipt = await ApprovedAsync(await RequestAsync("Receipt_Request", 100, partner: _partner, currency: "USD"));
        await PayAsync(receipt.Request.Id, 40, "T-1", "USD");

        var flow = (await _app.Send(new GetCashFlowQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)))).Value;
        Assert.Equal((30m, 0m), (flow.Rows.Single(r => r.CurrencyCode == "VND").Outflow, flow.Rows.Single(r => r.CurrencyCode == "VND").Inflow));
        Assert.Equal(40m, flow.Rows.Single(r => r.CurrencyCode == "USD").Inflow); // không quy đổi tiền tệ
        Assert.Equal(50m, flow.Planned.Single(p => p.CurrencyCode == "VND").PlannedOutflow);
        Assert.Equal(60m, flow.Planned.Single(p => p.CurrencyCode == "USD").PlannedInflow);
        Assert.Equal("2026-11", flow.Rows.First().Month);
    }

    [Fact]
    public async Task PUR_partner_code_is_unique_and_inactive_partner_cannot_be_used_for_new_requests()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Conflict, (await _app.Send(new CreatePartnerCommand("NCC01", "Trùng mã", "Supplier", null, null))).Error.Type);
        var partner = (await _app.Send(new GetPartnerQuery(_partner))).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new UpdatePartnerCommand(_partner, V(partner.RowVersion), "NCC02", "A", "Supplier", null, null)))
            .Error.Type); // mã không đổi
        var inactive = (await _app.Send(new SetPartnerActiveCommand(_partner, V(partner.RowVersion), false))).Value;
        Assert.Equal("Inactive", inactive.Status);
        Assert.Equal("FIN_PARTNER_NOT_USABLE", (await RequestAsync("Payment_Request", 10, partner: _partner)).Error.Code);
    }

    // ---- Phạm vi ----

    [Fact]
    public async Task Budget_and_request_lists_follow_department_and_self_scope()
    {
        await SeedAsync();
        var budget = await ActiveBudgetAsync();
        var otherUnit = (await _app.Send(new CreateDepartmentCommand("KHAC", "Khoa khác", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        var own = await RequestAsync("Advance", 10, employee: _employee, due: new DateOnly(2026, 12, 1));
        Assert.True(own.IsSuccess);

        _app.Permissions.Scopes[FinancePermissions.BudgetRead] = [new PermissionScope(ScopeTypes.Department, otherUnit)];
        Assert.Empty((await _app.Send(new ListBudgetsQuery(new(1, 20, null), null, null))).Value.Items);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetBudgetQuery(budget.Budget.Id))).Error.Type);

        _app.Permissions.Scopes[FinancePermissions.RequestRead] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = Guid.NewGuid(); // người khác, không gắn nhân viên
        Assert.Empty((await _app.Send(new ListFinanceRequestsQuery(new(1, 20, null), null, null, null, null))).Value.Items);
        _app.Permissions.Scopes[FinancePermissions.DebtRead] = [new PermissionScope(ScopeTypes.Department, _unit)];
        Assert.Equal("FIN_COMPANY_SCOPE_REQUIRED", (await _app.Send(new ListDebtsQuery(new(1, 20, null), null, null, null))).Error.Code);
    }

    public void Dispose() => _app.Dispose();
}
