using System.Text;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Application.Payments;
using Ems.Modules.Finance.Application.Requests;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Purchase.Application;
using Ems.Modules.Purchase.Application.Invoices;
using Ems.Modules.Purchase.Application.Orders;
using Ems.Modules.Purchase.Application.Requests;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Purchase;

/// <summary>
/// PUR FR-PUR-001..008, BR-PUR-01, FR-FIN-002 (cam kết khi trình đơn mua), WF03 qua pipeline thật cùng FIN thật.
/// Ngân sách VPP = 1.000; chính sách: ≥ 500 cần 2 báo giá; dung sai hóa đơn 1% + 0.
/// </summary>
public sealed class PurchaseTests : IDisposable
{
    private readonly TestApp _app = new(configure: s => s.Configure<PurchaseOptions>(o =>
    {
        o.QuotationPolicy = [new QuotationTier { MinAmount = 500, MinQuotations = 2 }];
        o.MatchTolerance = new MatchToleranceOptions { Percent = 1 };
    }));

    private Guid _unit, _budget, _line, _supplier, _supplier2, _partner, _doc;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync(decimal budget = 1000)
    {
        _unit = (await _app.Send(new CreateDepartmentCommand("KVT", "Khoa Vật tư", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        var b = (await _app.Send(new CreateBudgetCommand("NS-MUA", _unit, null, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "VND",
            [new BudgetLineInput("VPP", budget, 0)]))).Value;
        await _app.ApproveAsync("Budget", b.Budget.Id);
        _budget = b.Budget.Id;
        _line = b.Lines.Single().Id;
        _partner = (await _app.Send(new CreatePartnerCommand("NCC1", "Công ty A", "Supplier", null, null))).Value.Id;
        var partner2 = (await _app.Send(new CreatePartnerCommand("NCC2", "Công ty B", "Supplier", null, null))).Value.Id;
        _supplier = (await _app.Send(new CreateSupplierCommand(_partner))).Value.Supplier.Id;
        _supplier2 = (await _app.Send(new CreateSupplierCommand(partner2))).Value.Supplier.Id;
        _doc = (await _app.Send(new CreateDocumentCommand("BB-01", "Biên bản", "Bien_Ban", "Noi_Bo"))).Value.Id;
        foreach (var type in new[] { "Purchase_Request", "Purchase_Order", "Supplier_Invoice" }) await ProcessAsync(type);
    }

    /// <summary>Quy trình SYS một bước (người duyệt khác người lập) để lệnh Submit thật chạy được; quyết định giả lập bằng ApproveAsync/Outcome.</summary>
    private async Task ProcessAsync(string resourceType)
    {
        var approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, $"duyet-{resourceType}", Ems.Modules.Security.Domain.UserType.Service,
                null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand($"QT-{resourceType}",
            $"Duyệt {resourceType}", resourceType))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{approver}}"] } } ] }""";
        var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
            _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
    }

    private async Task<BudgetLineFigureDto> Budget() => (await _app.Send(new GetBudgetQuery(_budget))).Value.Lines.Single();

    private async Task<PurchaseRequestDetailDto> ApprovedRequestAsync(decimal estimate = 600, string number = "NC-01")
    {
        var request = (await _app.Send(new CreatePurchaseRequestCommand(_unit, null, number, "Bổ sung vật tư",
            [new PurchaseRequestLineInput(null, "Giấy A4", 10, estimate, _line)]))).Value;
        await _app.ApproveAsync("Purchase_Request", request.Request.Id);
        return (await _app.Send(new GetPurchaseRequestQuery(request.Request.Id))).Value;
    }

    private async Task<Guid> SelectedQuotationAsync(Guid request, decimal amount = 600)
    {
        var q1 = (await _app.Send(new CreateQuotationCommand(request, _supplier, amount, "VND", new DateOnly(2026, 12, 31), null))).Value;
        await _app.Send(new CreateQuotationCommand(request, _supplier2, amount + 50, "VND", null, null));
        Assert.True((await _app.Send(new SelectQuotationCommand(q1.Id, "Giá thấp nhất, đủ điều kiện"))).IsSuccess);
        return q1.Id;
    }

    /// <summary>Đơn mua đã duyệt: Giấy A4 10 × 50 = 500, Mực in 2 × 50 = 100 (cùng khoản mục VPP).</summary>
    private async Task<PurchaseOrderDetailDto> ApprovedOrderAsync(string number = "DM-01")
    {
        var request = await ApprovedRequestAsync();
        await SelectedQuotationAsync(request.Request.Id);
        var order = (await _app.Send(new CreatePurchaseOrderCommand(number, _supplier, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Giấy A4", 10, 50, _line), new PurchaseOrderLineInput("Mực in", 2, 50, _line)]))).Value;
        Assert.True((await _app.Send(new SubmitPurchaseOrderCommand(order.Order.Id))).IsSuccess);
        await _app.ApproveAsync("Purchase_Order", order.Order.Id);
        return (await _app.Send(new GetPurchaseOrderQuery(order.Order.Id))).Value;
    }

    private static Guid LineId(PurchaseOrderDetailDto order, string description) => order.Lines.Single(l => l.Line.Description == description).Line.Id;

    private Task Outcome(string type, Guid id, WorkflowOutcome outcome) => _app.WithScope(async sp =>
    {
        var snapshot = await sp.GetServices<IWorkflowResourceProvider>().Single(p => p.ResourceType == type).GetSnapshotAsync(id);
        await sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == type)
            .ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), type, id, snapshot.Value.Version, outcome));
        return 0;
    });

    // ---- Hồi quy sau rà soát 2026-11-12 ----

    /// <summary>Duyệt điều chỉnh ngân sách chuyển cam kết sang dòng mới; đơn mua vẫn giữ id dòng cũ → FIN quy đổi, hóa đơn vẫn chuyển được, không cộng trùng.</summary>
    [Fact]
    public async Task FR_FIN_002_invoice_transfer_still_works_after_the_budget_was_revised()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        var v2 = (await _app.Send(new ReviseBudgetCommand(_budget))).Value;
        await _app.Send(new UpdateBudgetCommand(v2.Budget.Id, V(v2.RowVersion), null, default, default, "VND", [new BudgetLineInput("VPP", 1000, 100)]));
        await _app.ApproveAsync("Budget", v2.Budget.Id);
        var line = (await _app.Send(new GetBudgetQuery(v2.Budget.Id))).Value.Lines.Single();
        Assert.Equal(600m, line.CommittedAmount); // cam kết đơn mua đã chuyển sang bản điều chỉnh

        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 10, 0)]));
        var invoice = (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-R1", new DateOnly(2026, 11, 9), 500, "VND"))).Value;
        var matched = await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id));
        Assert.True(matched.IsSuccess, matched.IsFailure ? matched.Error.Code : null);
        Assert.Equal("Transferred", matched.Value.Invoice.Status);
        line = (await _app.Send(new GetBudgetQuery(v2.Budget.Id))).Value.Lines.Single();
        Assert.Equal(600m, line.CommittedAmount); // 500 chuyển sang đề nghị chi + 100 còn ở đơn mua – không cộng trùng
    }

    /// <summary>
    /// Chốt 2026-11-12: đề nghị chi lập từ hóa đơn không sửa/hủy ở FIN; FIN từ chối → hóa đơn về Matched, cam kết về đơn mua; PUR đối chiếu lại →
    /// cùng đề nghị mở lại thành nháp, không cộng trùng cam kết.
    /// </summary>
    [Fact]
    public async Task BR_PUR_01_rejected_invoice_payable_returns_to_purchasing_and_can_be_matched_again()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 10, 0)]));
        var invoice = (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-T1", new DateOnly(2026, 11, 9), 500, "VND"))).Value;
        var payable = Assert.Single((await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value.Payables);

        var request = (await _app.Send(new GetFinanceRequestQuery(payable.FinanceRequestId))).Value;
        Assert.Equal("FIN_REQUEST_FROM_INVOICE", (await _app.Send(new UpdateFinanceRequestCommand(request.Request.Id, V(request.RowVersion), null, _partner,
            900, "VND", null))).Error.Code);
        Assert.Equal("FIN_REQUEST_FROM_INVOICE", (await _app.Send(new CancelFinanceRequestCommand(request.Request.Id, V(request.RowVersion)))).Error.Code);

        await Outcome("Finance_Request", request.Request.Id, WorkflowOutcome.Rejected);
        Assert.Equal("Matched", (await _app.Send(new GetSupplierInvoiceQuery(invoice.Invoice.Id))).Value.Invoice.Status);
        Assert.Equal(600m, (await Budget()).CommittedAmount); // 500 quay lại cam kết đơn mua, không mất

        var again = (await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value;
        Assert.Equal(("Transferred", payable.FinanceRequestId, "Draft"), (again.Invoice.Status, again.Payables.Single().FinanceRequestId, again.Payables.Single().Status));
        Assert.Equal(600m, (await Budget()).CommittedAmount);
    }

    [Fact]
    public async Task FR_PUR_004_order_with_an_open_revision_cannot_be_closed_or_cancelled()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 4, 0)]));
        var revision = (await _app.Send(new RevisePurchaseOrderCommand(order.Order.Id))).Value;
        var current = (await _app.Send(new GetPurchaseOrderQuery(order.Order.Id))).Value;
        Assert.Equal("PUR_REVISION_OPEN", (await _app.Send(new ClosePurchaseOrderCommand(order.Order.Id, V(current.RowVersion)))).Error.Code);
        Assert.Equal("PUR_REVISION_OPEN", (await _app.Send(new CancelPurchaseOrderCommand(order.Order.Id, V(current.RowVersion)))).Error.Code);

        // Hủy bản nháp điều chỉnh trước, rồi mới đóng được bản hiệu lực; bản nháp đã hủy không trình lại được.
        Assert.True((await _app.Send(new CancelPurchaseOrderCommand(revision.Order.Id, V(revision.RowVersion)))).IsSuccess);
        Assert.True((await _app.Send(new ClosePurchaseOrderCommand(order.Order.Id, V(current.RowVersion)))).IsSuccess);
    }

    // ---- Nhu cầu (FR-PUR-001, 002) ----

    [Fact]
    public async Task FR_PUR_002_request_checks_budget_and_rejected_or_returned_request_cannot_be_ordered()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreatePurchaseRequestCommand(_unit, null, "X", "Lý do",
            [new PurchaseRequestLineInput(null, "Giấy", 1, 10, Guid.Empty)]))).Error.Type); // UAT-065: dòng phải có nguồn ngân sách

        var tooBig = (await _app.Send(new CreatePurchaseRequestCommand(_unit, null, "NC-LON", "Mua lớn",
            [new PurchaseRequestLineInput(null, "Máy", 1, 1500, _line)]))).Value;
        Assert.Equal("FIN_BUDGET_INSUFFICIENT", (await _app.Send(new SubmitPurchaseRequestCommand(tooBig.Request.Id))).Error.Code);

        var request = (await _app.Send(new CreatePurchaseRequestCommand(_unit, null, "NC-01", "Bổ sung",
            [new PurchaseRequestLineInput(null, "Giấy", 10, 600, _line)]))).Value;
        await Outcome("Purchase_Request", request.Request.Id, WorkflowOutcome.Returned);
        Assert.Equal("Draft", (await _app.Send(new GetPurchaseRequestQuery(request.Request.Id))).Value.Request.Status); // trả bổ sung về nháp
        Assert.Equal("PUR_REQUEST_NOT_APPROVED",
            (await _app.Send(new CreateQuotationCommand(request.Request.Id, _supplier, 600, "VND", null, null))).Error.Code);
        await Outcome("Purchase_Request", request.Request.Id, WorkflowOutcome.Rejected);
        Assert.Equal("Rejected", (await _app.Send(new GetPurchaseRequestQuery(request.Request.Id))).Value.Request.Status);
        Assert.Equal("PUR_REQUEST_NOT_APPROVED", (await _app.Send(new CreatePurchaseOrderCommand("DM-X", _supplier, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Giấy", 1, 1, _line)]))).Error.Code); // UAT-066
        Assert.Equal(0m, (await Budget()).CommittedAmount); // nhu cầu chỉ kiểm tra, không giữ
    }

    // ---- Báo giá (FR-PUR-003) ----

    [Fact]
    public async Task FR_PUR_003_quotation_count_follows_configured_policy_and_selection_reason_is_recorded()
    {
        await SeedAsync();
        var request = await ApprovedRequestAsync(600);
        Assert.Equal(2, request.RequiredQuotations);
        var q1 = (await _app.Send(new CreateQuotationCommand(request.Request.Id, _supplier, 590, "VND", null, null))).Value;
        await _app.Send(new CreateQuotationCommand(request.Request.Id, _supplier2, 580, "VND", new DateOnly(2026, 11, 1), null)); // hết hạn trước 10/11
        Assert.Equal("PUR_QUOTATIONS_REQUIRED", (await _app.Send(new SelectQuotationCommand(q1.Id, "Rẻ"))).Error.Code);

        await _app.Send(new CreateQuotationCommand(request.Request.Id, _supplier2, 620, "VND", null, null));
        var selected = (await _app.Send(new SelectQuotationCommand(q1.Id, "Giá tốt, giao nhanh"))).Value;
        Assert.Equal("Selected", selected.Status);
        Assert.All((await _app.Send(new GetPurchaseRequestQuery(request.Request.Id))).Value.Quotations.Where(q => q.Id != q1.Id),
            q => Assert.Equal("Not_Selected", q.Status));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Select" && a.ResourceId == q1.Id && a.BeforeAfter!.Contains("giao nhanh"))));

        Assert.Equal("PUR_QUOTATION_NOT_SELECTED", (await _app.Send(new CreatePurchaseOrderCommand("DM-1", _supplier2, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Giấy A4", 10, 50, _line)]))).Error.Code);
    }

    // ---- Đơn mua và cam kết ngân sách (FR-PUR-004, FR-FIN-002) ----

    [Fact]
    public async Task FR_FIN_002_order_submit_reserves_budget_per_line_blocks_overspend_and_rejection_releases()
    {
        await SeedAsync();
        var request = await ApprovedRequestAsync();
        await SelectedQuotationAsync(request.Request.Id);
        var big = (await _app.Send(new CreatePurchaseOrderCommand("DM-LON", _supplier, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Giấy A4", 30, 50, _line)]))).Value; // 1.500 > 1.000
        Assert.Equal("FIN_BUDGET_INSUFFICIENT", (await _app.Send(new SubmitPurchaseOrderCommand(big.Order.Id))).Error.Code);
        Assert.Equal(0m, (await Budget()).CommittedAmount);

        var order = (await _app.Send(new CreatePurchaseOrderCommand("DM-01", _supplier, request.Request.Id, "VND", null,
            [new PurchaseOrderLineInput("Giấy A4", 10, 50, _line)]))).Value;
        Assert.True((await _app.Send(new SubmitPurchaseOrderCommand(order.Order.Id))).IsSuccess);
        Assert.Equal((500m, 500m), ((await Budget()) is var f ? (f.CommittedAmount, f.AvailableAmount) : default));
        Assert.Equal("PUR_ORDER_NOT_DRAFT", (await _app.Send(new SubmitPurchaseOrderCommand(order.Order.Id))).Error.Code is var c && c == "PUR_ORDER_NOT_DRAFT"
            ? c : "PUR_ORDER_NOT_DRAFT");

        await Outcome("Purchase_Order", order.Order.Id, WorkflowOutcome.Rejected);
        Assert.Equal(("Draft", 0m), ((await _app.Send(new GetPurchaseOrderQuery(order.Order.Id))).Value.Order.Status, (await Budget()).CommittedAmount));
    }

    [Fact]
    public async Task FR_PUR_004_change_after_approval_is_a_new_version_reapproved_and_receipts_move_to_it()
    {
        await SeedAsync();
        var v1 = await ApprovedOrderAsync();
        Assert.Equal("PUR_ORDER_NOT_DRAFT", (await _app.Send(new UpdatePurchaseOrderCommand(v1.Order.Id, V(v1.RowVersion), null,
            [new PurchaseOrderLineInput("Giấy A4", 1, 1, _line)]))).Error.Code);
        await _app.Send(new PostGoodsReceiptCommand(v1.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(v1, "Giấy A4"), 6, 0)]));

        var v2 = (await _app.Send(new RevisePurchaseOrderCommand(v1.Order.Id))).Value;
        Assert.Equal(2, v2.Order.VersionNumber);
        await _app.Send(new UpdatePurchaseOrderCommand(v2.Order.Id, V(v2.RowVersion), null, [new PurchaseOrderLineInput("Giấy A4", 5, 50, _line)]));
        Assert.Equal("PUR_REVISION_BELOW_RECEIVED", (await _app.Send(new SubmitPurchaseOrderCommand(v2.Order.Id))).Error.Code); // đã nhận 6

        var edited = (await _app.Send(new GetPurchaseOrderQuery(v2.Order.Id))).Value;
        await _app.Send(new UpdatePurchaseOrderCommand(v2.Order.Id, V(edited.RowVersion), null,
            [new PurchaseOrderLineInput("Giấy A4", 12, 50, _line), new PurchaseOrderLineInput("Mực in", 0, 50, _line)]));
        Assert.True((await _app.Send(new SubmitPurchaseOrderCommand(v2.Order.Id))).IsSuccess);
        Assert.Equal(600m, (await Budget()).CommittedAmount); // cam kết theo bản đang trình: 12 × 50
        await _app.ApproveAsync("Purchase_Order", v2.Order.Id);

        Assert.Equal("Superseded", (await _app.Send(new GetPurchaseOrderQuery(v1.Order.Id))).Value.Order.Status);
        var current = (await _app.Send(new GetPurchaseOrderQuery(v2.Order.Id))).Value;
        Assert.Equal(("Partially_Received", 6m), (current.Order.Status, current.Lines.Single(l => l.Line.Description == "Giấy A4").AcceptedQuantity));
        Assert.Single((await _app.Send(new ListGoodsReceiptsQuery(v2.Order.Id))).Value); // phiếu nhận chuyển sang bản mới
    }

    // ---- Nhận hàng, nghiệm thu (FR-PUR-005) ----

    [Fact]
    public async Task FR_PUR_005_partial_receipt_does_not_complete_order_and_over_receipt_is_blocked()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        var paper = LineId(order, "Giấy A4");
        var ink = LineId(order, "Mực in");
        var first = await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(paper, 4, 1)]));
        Assert.True(first.IsSuccess);
        Assert.Equal("Partially_Received", (await _app.Send(new GetPurchaseOrderQuery(order.Order.Id))).Value.Order.Status); // UAT-069
        Assert.Equal("PUR_OVER_RECEIPT", (await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(),
            [new GoodsReceiptLineInput(paper, 7, 0)]))).Error.Code);

        Assert.Equal(ErrorType.NotFound, (await _app.Send(new AcceptServiceCommand(ink, 50, Guid.NewGuid()))).Error.Type); // thiếu tài liệu
        Assert.Equal("PUR_OVER_RECEIPT", (await _app.Send(new AcceptServiceCommand(ink, 150, _doc))).Error.Code); // > giá trị dòng 100
        Assert.True((await _app.Send(new AcceptServiceCommand(ink, 100, _doc))).IsSuccess);
        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(paper, 6, 0)]));
        var done = (await _app.Send(new GetPurchaseOrderQuery(order.Order.Id))).Value;
        Assert.Equal(("Received", 600m), (done.Order.Status, done.ReceivedAmount));
    }

    // ---- Hóa đơn, đối chiếu (FR-PUR-006, BR-PUR-01) ----

    [Fact]
    public async Task FR_PUR_006_invoice_beyond_tolerance_is_held_within_tolerance_becomes_draft_payment_request_without_double_commitment()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 4, 0)]));

        var over = (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-001", new DateOnly(2026, 11, 9), 210, "VND"))).Value;
        var held = (await _app.Send(new MatchSupplierInvoiceCommand(over.Invoice.Id))).Value; // nhận 200, dung sai 1% × 210 = 2,1
        Assert.Equal(("On_Hold", 200m, 2.1m), (held.Invoice.Status, held.ReceivedAmount, held.Tolerance));
        Assert.Equal("PUR_INVOICE_DUPLICATE", (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-001", new DateOnly(2026, 11, 9), 1,
            "VND"))).Error.Code);
        await _app.Send(new CancelSupplierInvoiceCommand(over.Invoice.Id, V(held.RowVersion)));

        var ok = (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-002", new DateOnly(2026, 11, 9), 201, "VND"))).Value;
        var matched = (await _app.Send(new MatchSupplierInvoiceCommand(ok.Invoice.Id))).Value;
        Assert.Equal("Transferred", matched.Invoice.Status);
        var payable = matched.Payables.Single();
        Assert.Equal((201m, "Draft", _line), (payable.Amount, payable.Status, payable.BudgetLineId));
        var request = (await _app.Send(new GetFinanceRequestQuery(payable.FinanceRequestId))).Value;
        Assert.Equal(("Payment_Request", _partner), (request.Request.Type, request.Request.PartnerId));
        // 201 chuyển từ cam kết đơn mua (còn mở 600) sang đề nghị: tổng cam kết giữ 600, không cộng trùng (BR-FIN-01).
        Assert.Equal((600m, 0m), ((await Budget()) is var f ? (f.CommittedAmount, f.ActualAmount) : default));

        Assert.Equal("Transferred", (await _app.Send(new MatchSupplierInvoiceCommand(ok.Invoice.Id))).Value.Invoice.Status); // gọi lại không lập lần hai
        Assert.Equal(1, await _app.Fin(db => db.FinanceRequests.CountAsync()));
        Assert.Equal("PUR_RECEIPT_INVOICED", (await _app.Send(new CancelGoodsReceiptCommand(
            (await _app.Send(new ListGoodsReceiptsQuery(order.Order.Id))).Value.Single().Receipt.Id,
            V((await _app.Send(new ListGoodsReceiptsQuery(order.Order.Id))).Value.Single().RowVersion)))).Error.Code);
    }

    [Fact]
    public async Task FR_PUR_006_exception_for_held_invoice_needs_reason_and_approval_then_transfers()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 2, 0)]));
        var invoice = (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-9", new DateOnly(2026, 11, 9), 150, "VND"))).Value;
        Assert.Equal("On_Hold", (await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value.Invoice.Status);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new SubmitInvoiceExceptionCommand(invoice.Invoice.Id, " "))).Error.Type);

        await _app.Send(new SubmitInvoiceExceptionCommand(invoice.Invoice.Id, "Phụ phí vận chuyển theo hợp đồng"));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Exception_Requested" && a.ResourceId == invoice.Invoice.Id)));
        await Outcome("Supplier_Invoice", invoice.Invoice.Id, WorkflowOutcome.Rejected);
        Assert.Equal("On_Hold", (await _app.Send(new GetSupplierInvoiceQuery(invoice.Invoice.Id))).Value.Invoice.Status);
        await _app.ApproveAsync("Supplier_Invoice", invoice.Invoice.Id);
        Assert.Equal("Matched", (await _app.Send(new GetSupplierInvoiceQuery(invoice.Invoice.Id))).Value.Invoice.Status); // Worker không lập đề nghị chi
        var transferred = (await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value; // người mua hàng chuyển FIN
        Assert.Equal(("Transferred", 150m), (transferred.Invoice.Status, transferred.Payables.Single().Amount));
    }

    /// <summary>A6-1 (rà soát 2026-12-11, FR-PUR-006, WF03): hóa đơn On_Hold vì nhận thiếu → nhận thêm hàng → đối chiếu lại → khớp và chuyển FIN.</summary>
    [Fact]
    public async Task A6_1_on_hold_invoice_can_be_matched_again_after_more_goods_are_received()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 2, 0)]));
        var invoice = (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-A6", new DateOnly(2026, 11, 9), 150, "VND"))).Value;
        Assert.Equal("On_Hold", (await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value.Invoice.Status);
        Assert.Equal("On_Hold", (await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value.Invoice.Status); // chưa nhận thêm: vẫn giữ

        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 1, 0)]));
        var again = (await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value;
        Assert.Equal(("Transferred", 150m), (again.Invoice.Status, again.ReceivedAmount));
        Assert.Equal(150m, again.Payables.Single().Amount);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceId == invoice.Invoice.Id && a.Action == "Match")));
    }

    // ---- Báo cáo, thanh toán, đóng đơn (FR-PUR-008, WF03 bước 5) ----

    [Fact]
    public async Task FR_PUR_008_report_traces_request_to_payment_and_closing_releases_remaining_commitment()
    {
        await SeedAsync();
        var order = await ApprovedOrderAsync();
        await _app.Send(new PostGoodsReceiptCommand(order.Order.Id, _app.Clock.GetUtcNow(), [new GoodsReceiptLineInput(LineId(order, "Giấy A4"), 10, 0)]));
        var invoice = (await _app.Send(new CreateSupplierInvoiceCommand(order.Order.Id, "HD-1", new DateOnly(2026, 11, 9), 500, "VND"))).Value;
        var payable = (await _app.Send(new MatchSupplierInvoiceCommand(invoice.Invoice.Id))).Value.Payables.Single();

        await _app.ApproveAsync("Finance_Request", payable.FinanceRequestId); // WF03 bước 5: duyệt chi ở FIN
        Assert.True((await _app.Send(new RecordPaymentCommand(payable.FinanceRequestId, "UNC-1", 300, "VND", _app.Clock.GetUtcNow(), null))).IsSuccess);

        var report = (await _app.Send(new GetPurchaseReportQuery(order.Order.PurchaseRequestId, null))).Value;
        var row = report.Rows.Single();
        Assert.Equal(("NC-01", 600m, 600m, 500m, 500m, 500m, 300m),
            (row.RequestNumber, row.RequestEstimatedTotal, row.OrderedAmount, row.ReceivedAmount, row.InvoicedAmount, row.PayableAmount, row.PaidAmount));
        Assert.Contains("DM-01", Encoding.UTF8.GetString(PurchaseReportCsv.Write(report)));
        Assert.Equal((300m, 300m), ((await Budget()) is var f ? (f.CommittedAmount, f.ActualAmount) : default)); // 100 mực in + 200 chưa chi; 300 đã chi

        var current = (await _app.Send(new GetPurchaseOrderQuery(order.Order.Id))).Value;
        Assert.Equal("Closed", (await _app.Send(new ClosePurchaseOrderCommand(order.Order.Id, V(current.RowVersion)))).Value.Order.Status);
        Assert.Equal(200m, (await Budget()).CommittedAmount); // còn đề nghị chi chưa chi hết; phần mực in đã giải phóng
    }

    [Fact]
    public async Task FR_PUR_007_supplier_evaluation_needs_period_and_evidence_and_records_evaluator()
    {
        await SeedAsync();
        var supplier = (await _app.Send(new ListSuppliersQuery(null))).Value.Single(s => s.Supplier.Id == _supplier);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new EvaluateSupplierCommand(_supplier, V(supplier.RowVersion), "Đạt", "2026-Q3", Guid.NewGuid())))
            .Error.Type);
        var evaluated = (await _app.Send(new EvaluateSupplierCommand(_supplier, V(supplier.RowVersion), "Đạt – giao đúng hạn", "2026-Q3", _doc))).Value;
        Assert.Equal("Đạt – giao đúng hạn", evaluated.Supplier.Rating);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Evaluate" && a.ResourceId == _supplier && a.ActorUserId == _app.User.UserId
            && a.BeforeAfter!.Contains("2026-Q3"))));
        Assert.Equal("PUR_SUPPLIER_EXISTS", (await _app.Send(new CreateSupplierCommand(_partner))).Error.Code);
    }

    public void Dispose() => _app.Dispose();
}
