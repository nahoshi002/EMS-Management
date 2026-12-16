using System.Text.RegularExpressions;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Purchase.Domain;

/// <summary>Vai trò nhà cung cấp của đối tác (một vai trò mỗi đối tác). Đánh giá (FR-PUR-007) lưu kết luận mới nhất ở Supplier_Rating.</summary>
public sealed partial class Supplier
{
    public static Supplier Create(Guid companyId, Guid partnerId) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), PartnerId = Guard.Required(partnerId, "partnerId"), Status = SupplierStatus.Active };

    public bool IsActive => Status == SupplierStatus.Active;

    public void Evaluate(string rating) => Rating = Guard.Required(rating, "rating", 100);

    public void Deactivate() => Status = SupplierStatus.Inactive;

    public void Activate() => Status = SupplierStatus.Active;
}

/// <summary>
/// Nhu cầu mua (FR-PUR-001, 002, CL05 <c>Purchase_Request_Submit()</c>).
/// <code>Draft ─(SYS duyệt)→ Approved ─→ Closed ; Draft ─từ chối→ Rejected ; trả bổ sung → Draft ; Draft|Approved (chưa có đơn mua) → Cancelled</code>
/// Từ chối, nháp hoặc đã hủy không phát sinh đơn mua (UAT-066).
/// </summary>
public sealed partial class PurchaseRequest
{
    /// <param name="projectId">FR-PUR-001 "tạo từ phòng ban, dự án": dự án đang thực hiện (kiểm tra qua PRJ Contracts ở use case).</param>
    public static PurchaseRequest Create(Guid companyId, Guid departmentId, string number, string reason, Guid? projectId = null) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            DepartmentId = Guard.Required(departmentId, "departmentId"),
            ProjectId = projectId,
            Number = Guard.Required(number, "number", 50),
            Reason = Guard.Required(reason, "reason", 1000),
            Status = PurchaseRequestStatus.Draft,
        };

    public bool IsDraft => Status == PurchaseRequestStatus.Draft;

    public void Update(Guid departmentId, string reason)
    {
        Guard.Against(!IsDraft, PurchaseErrors.RequestNotDraft);
        DepartmentId = Guard.Required(departmentId, "departmentId");
        Reason = Guard.Required(reason, "reason", 1000);
    }

    public void Approve() => Move(PurchaseRequestStatus.Draft, PurchaseRequestStatus.Approved);

    public void Reject() => Move(PurchaseRequestStatus.Draft, PurchaseRequestStatus.Rejected);

    public void Close() => Move(PurchaseRequestStatus.Approved, PurchaseRequestStatus.Closed);

    public void Cancel()
    {
        Guard.Against(Status is not (PurchaseRequestStatus.Draft or PurchaseRequestStatus.Approved), PurchaseErrors.RequestNotCancellable);
        Status = PurchaseRequestStatus.Cancelled;
    }

    private void Move(PurchaseRequestStatus from, PurchaseRequestStatus to)
    {
        Guard.Against(Status != from, from == PurchaseRequestStatus.Draft ? PurchaseErrors.RequestNotDraft : PurchaseErrors.RequestNotApproved);
        Status = to;
    }
}

/// <summary>Dòng nhu cầu: hàng hóa/dịch vụ, số lượng, dự toán và nguồn ngân sách (UAT-065). Số lượng 0 = bỏ dòng khỏi nháp (không xóa cứng).</summary>
public sealed partial class PurchaseRequestLine
{
    public static PurchaseRequestLine Create(Guid companyId, Guid requestId, string description, decimal quantity, decimal estimatedAmount, Guid budgetLineId)
    {
        var line = new PurchaseRequestLine { CompanyId = Guard.Required(companyId, "companyId"), PurchaseRequestId = Guard.Required(requestId, "requestId") };
        line.Set(description, quantity, estimatedAmount, budgetLineId);
        return line;
    }

    public void Set(string description, decimal quantity, decimal estimatedAmount, Guid budgetLineId)
    {
        Guard.Against(quantity < 0 || estimatedAmount < 0, PurchaseErrors.QuantityInvalid);
        Description = Guard.Required(description, "description", 500);
        Quantity = quantity;
        EstimatedAmount = estimatedAmount;
        BudgetLineId = Guard.Required(budgetLineId, "budgetLineId");
    }
}

/// <summary>Báo giá của nhà cung cấp cho một nhu cầu đã duyệt (FR-PUR-003). Chọn một báo giá kèm căn cứ; báo giá khác Not_Selected.</summary>
public sealed partial class SupplierQuotation
{
    public static SupplierQuotation Create(Guid companyId, Guid supplierId, Guid requestId, decimal amount, string currencyCode, DateOnly? validTo,
        Guid? documentId)
    {
        Guard.Against(amount <= 0, PurchaseErrors.AmountNotPositive);
        return new SupplierQuotation
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            SupplierId = Guard.Required(supplierId, "supplierId"),
            PurchaseRequestId = Guard.Required(requestId, "requestId"),
            Amount = amount,
            CurrencyCode = Currency.Code(currencyCode),
            ValidTo = validTo,
            DocumentId = documentId,
            Status = SupplierQuotationStatus.Received,
        };
    }

    /// <summary>Còn hiệu lực tại ngày (Valid_To tính cả ngày cuối; trống = không ghi hạn).</summary>
    public bool IsValidOn(DateOnly date) => ValidTo is null || date <= ValidTo;

    public void Select(DateOnly today)
    {
        Guard.Against(!IsValidOn(today), PurchaseErrors.QuotationExpired);
        Status = SupplierQuotationStatus.Selected;
    }

    public void Unselect() => Status = SupplierQuotationStatus.Not_Selected;
}

/// <summary>
/// Đơn mua có phiên bản (FR-PUR-004, CL05 <c>Purchase_Order_Approve()</c>).
/// <code>Draft ─(SYS duyệt)→ Approved ─nhận một phần→ Partially_Received ─nhận đủ→ Received ─→ Closed ; Draft|Approved (chưa nhận) → Cancelled</code>
/// Đổi sau duyệt = phiên bản mới cùng số (nháp) → duyệt lại; duyệt xong bản trước Superseded, phiếu nhận/nghiệm thu/hóa đơn chuyển sang bản mới.
/// Nhận một phần không làm đơn mua thành hoàn thành (SQ04, UAT-069).
/// </summary>
public sealed partial class PurchaseOrder
{
    public static PurchaseOrder Create(Guid companyId, string number, int versionNumber, Guid supplierId, Guid? requestId, string currencyCode,
        Guid? contractDocumentId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Number = Guard.Required(number, "number", 50),
            VersionNumber = versionNumber,
            SupplierId = Guard.Required(supplierId, "supplierId"),
            PurchaseRequestId = requestId,
            CurrencyCode = Currency.Code(currencyCode),
            ContractDocumentId = contractDocumentId,
            Status = PurchaseOrderStatus.Draft,
        };

    public bool IsDraft => Status == PurchaseOrderStatus.Draft;

    public bool IsRevision => VersionNumber > 1;

    /// <summary>Phiên bản đang hiệu lực, nhận hàng/hóa đơn được.</summary>
    public bool IsOpenForReceipt => Status is PurchaseOrderStatus.Approved or PurchaseOrderStatus.Partially_Received or PurchaseOrderStatus.Received;

    public void Update(Guid? contractDocumentId)
    {
        Guard.Against(!IsDraft, PurchaseErrors.OrderNotDraft);
        ContractDocumentId = contractDocumentId;
    }

    /// <summary>Duyệt xong: trạng thái theo khối lượng đã nhận/nghiệm thu (bản điều chỉnh có thể đã có phiếu nhận).</summary>
    public void Approve(ReceiptProgress progress)
    {
        Guard.Against(!IsDraft, PurchaseErrors.OrderNotDraft);
        Status = PurchaseOrderStatus.Approved;
        ApplyProgress(progress);
    }

    public void ApplyProgress(ReceiptProgress progress)
    {
        Guard.Against(!IsOpenForReceipt, PurchaseErrors.OrderNotOpen);
        Status = progress switch
        {
            ReceiptProgress.Complete => PurchaseOrderStatus.Received,
            ReceiptProgress.Partial => PurchaseOrderStatus.Partially_Received,
            _ => PurchaseOrderStatus.Approved,
        };
    }

    public void Supersede()
    {
        Guard.Against(!IsOpenForReceipt, PurchaseErrors.OrderNotOpen);
        Status = PurchaseOrderStatus.Superseded;
    }

    public void Close()
    {
        Guard.Against(!IsOpenForReceipt, PurchaseErrors.OrderNotOpen);
        Status = PurchaseOrderStatus.Closed;
    }

    public void Cancel(bool hasReceiptsOrInvoices)
    {
        Guard.Against(Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Approved) || hasReceiptsOrInvoices, PurchaseErrors.OrderNotCancellable);
        Status = PurchaseOrderStatus.Cancelled;
    }
}

public enum ReceiptProgress
{
    None,
    Partial,
    Complete,
}

/// <summary>Dòng đơn mua. Mô tả là khóa của dòng qua các phiên bản (duy nhất trong đơn). Giá trị = số lượng × đơn giá.</summary>
public sealed partial class PurchaseOrderLine
{
    /// <param name="itemId">Vật tư INV (hàng nhập kho, số lượng theo đơn vị cơ sở); trống = dịch vụ/hàng không qua kho.</param>
    public static PurchaseOrderLine Create(Guid companyId, Guid orderId, string description, decimal quantity, decimal unitPrice, Guid budgetLineId,
        Guid? itemId = null)
    {
        var line = new PurchaseOrderLine { CompanyId = Guard.Required(companyId, "companyId"), PurchaseOrderId = Guard.Required(orderId, "orderId") };
        line.Description = Guard.Required(description, "description", 500);
        line.Set(quantity, unitPrice, budgetLineId, itemId);
        return line;
    }

    public decimal Value => Math.Round(Quantity * UnitPrice, 4, MidpointRounding.AwayFromZero);

    public void Set(decimal quantity, decimal unitPrice, Guid budgetLineId, Guid? itemId = null)
    {
        Guard.Against(quantity < 0 || unitPrice < 0, PurchaseErrors.QuantityInvalid);
        Quantity = quantity;
        UnitPrice = unitPrice;
        BudgetLineId = Guard.Required(budgetLineId, "budgetLineId");
        ItemId = itemId;
    }

    /// <summary>Đã nhận/nghiệm thu đủ: đủ số lượng nhận đạt, hoặc giá trị nghiệm thu dịch vụ đủ giá trị dòng.</summary>
    public bool IsComplete(decimal acceptedQuantity, decimal acceptedServiceAmount) =>
        Quantity == 0 || acceptedQuantity >= Quantity || acceptedServiceAmount >= Value;
}

/// <summary>Phiếu nhận hàng (FR-PUR-005, CL05 <c>Goods_Receipt_Post()</c>): ghi nhận khi lập (Posted); hủy được khi phần nhận chưa được lập hóa đơn.</summary>
public sealed partial class GoodsReceipt
{
    public static GoodsReceipt Post(Guid companyId, Guid orderId, DateTimeOffset receivedAt) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PurchaseOrderId = Guard.Required(orderId, "orderId"),
            ReceivedAt = receivedAt,
            Status = GoodsReceiptStatus.Posted,
        };

    public void Cancel()
    {
        Guard.Against(Status != GoodsReceiptStatus.Posted, PurchaseErrors.ReceiptNotPosted);
        Status = GoodsReceiptStatus.Cancelled;
    }

    /// <summary>Phiếu nhập kho INV ghi sổ cho phần hàng nhận đạt có vật tư (chốt 2026-11-12).</summary>
    public void LinkStockMovement(Guid movementId) => StockMovementId = Guard.Required(movementId, "movementId");

    public void MoveTo(Guid orderId) => PurchaseOrderId = Guard.Required(orderId, "orderId");

    /// <summary>C8 (AC03 "Tạo thiết bị cá thể nếu cần"): dòng nhận đạt là thiết bị → AST tạo hồ sơ thiết bị nháp qua Outbox.</summary>
    public void RaiseEquipmentReceived(IReadOnlyList<GoodsReceiptEquipmentLine> lines)
    {
        if (lines.Count > 0) Raise(new GoodsReceiptEquipmentReceived(Id, PurchaseOrderId, lines));
    }
}

/// <summary>Dòng thiết bị nhận đạt: <paramref name="SerialNumber"/> = số sê-ri khi nhận 1 đơn vị có số lô/sê-ri.</summary>
public sealed record GoodsReceiptEquipmentLine(Guid GoodsReceiptLineId, Guid EquipmentTypeId, Guid? ItemId, string Description, int Quantity,
    string? SerialNumber);

/// <summary>Sự kiện tích hợp PUR → AST (C8). Khóa chống trùng theo phiếu nhận.</summary>
public sealed record GoodsReceiptEquipmentReceived(Guid GoodsReceiptId, Guid PurchaseOrderId, IReadOnlyList<GoodsReceiptEquipmentLine> Lines)
    : DomainEvent
{
    public override string? DeduplicationKey => $"{nameof(GoodsReceiptEquipmentReceived)}:{GoodsReceiptId:N}";
}

public sealed partial class GoodsReceiptLine
{
    public static GoodsReceiptLine Create(Guid companyId, Guid receiptId, Guid orderLineId, decimal accepted, decimal rejected)
    {
        Guard.Against(accepted < 0 || rejected < 0 || accepted + rejected == 0, PurchaseErrors.QuantityInvalid);
        return new GoodsReceiptLine
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            GoodsReceiptId = Guard.Required(receiptId, "receiptId"),
            PurchaseOrderLineId = Guard.Required(orderLineId, "orderLineId"),
            AcceptedQuantity = accepted,
            RejectedQuantity = rejected,
        };
    }

    public void MoveTo(Guid orderLineId) => PurchaseOrderLineId = Guard.Required(orderLineId, "orderLineId");
}

/// <summary>Nghiệm thu dịch vụ không qua kho (FR-PUR-005): giá trị được nghiệm thu kèm tài liệu bằng chứng (DOC).</summary>
public sealed partial class ServiceAcceptance
{
    public static ServiceAcceptance Accept(Guid companyId, Guid orderLineId, decimal amount, Guid documentId)
    {
        Guard.Against(amount <= 0, PurchaseErrors.AmountNotPositive);
        return new ServiceAcceptance
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PurchaseOrderLineId = Guard.Required(orderLineId, "orderLineId"),
            AcceptedAmount = amount,
            DocumentId = Guard.Required(documentId, "documentId"),
            Status = ServiceAcceptanceStatus.Accepted,
        };
    }

    public void Cancel()
    {
        Guard.Against(Status != ServiceAcceptanceStatus.Accepted, PurchaseErrors.ReceiptNotPosted);
        Status = ServiceAcceptanceStatus.Cancelled;
    }

    public void MoveTo(Guid orderLineId) => PurchaseOrderLineId = Guard.Required(orderLineId, "orderLineId");
}

/// <summary>
/// Hóa đơn nhà cung cấp – đối chiếu 3 chiều (FR-PUR-006, BR-PUR-01, CL05 <c>Supplier_Invoice_Match()</c>).
/// <code>Received ─đạt→ Matched ─lập đề nghị chi FIN→ Transferred ; Received ─ngoài dung sai→ On_Hold ─(SYS duyệt ngoại lệ)→ Matched ; → Cancelled</code>
/// </summary>
public sealed partial class SupplierInvoice
{
    public static SupplierInvoice Create(Guid companyId, Guid supplierId, Guid orderId, string number, DateOnly issuedDate, decimal amount, string currencyCode)
    {
        Guard.Against(amount <= 0, PurchaseErrors.AmountNotPositive);
        return new SupplierInvoice
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            SupplierId = Guard.Required(supplierId, "supplierId"),
            PurchaseOrderId = Guard.Required(orderId, "orderId"),
            Number = Guard.Required(number, "number", 100),
            IssuedDate = issuedDate,
            Amount = amount,
            CurrencyCode = Currency.Code(currencyCode),
            Status = SupplierInvoiceStatus.Received,
        };
    }

    /// <summary>Đã được tính vào giá trị đã lập hóa đơn của đơn mua.</summary>
    public bool CountsAsInvoiced => Status is SupplierInvoiceStatus.Matched or SupplierInvoiceStatus.Transferred;

    /// <summary>Kết quả đối chiếu: trong dung sai → Matched; ngoài → On_Hold (giữ để xử lý).</summary>
    public void ApplyMatch(bool withinTolerance)
    {
        Guard.Against(Status is not (SupplierInvoiceStatus.Received or SupplierInvoiceStatus.On_Hold), PurchaseErrors.InvoiceNotOpen);
        Status = withinTolerance ? SupplierInvoiceStatus.Matched : SupplierInvoiceStatus.On_Hold;
    }

    /// <summary>Ngoại lệ được duyệt (SYS): cho đối chiếu đạt kèm lý do.</summary>
    public void ApproveException()
    {
        Guard.Against(Status != SupplierInvoiceStatus.On_Hold, PurchaseErrors.InvoiceNotOnHold);
        Status = SupplierInvoiceStatus.Matched;
    }

    public void MarkTransferred()
    {
        Guard.Against(Status != SupplierInvoiceStatus.Matched, PurchaseErrors.InvoiceNotMatched);
        Status = SupplierInvoiceStatus.Transferred;
    }

    /// <summary>FIN từ chối đề nghị chi lập từ hóa đơn (chốt 2026-11-12): về Matched để hủy hóa đơn hoặc đối chiếu lại.</summary>
    public void ReturnFromFinance()
    {
        Guard.Against(Status != SupplierInvoiceStatus.Transferred, PurchaseErrors.InvoiceNotOpen);
        Status = SupplierInvoiceStatus.Matched;
    }

    public void Cancel()
    {
        Guard.Against(Status == SupplierInvoiceStatus.Transferred || Status == SupplierInvoiceStatus.Cancelled, PurchaseErrors.InvoiceNotOpen);
        Status = SupplierInvoiceStatus.Cancelled;
    }

    public void MoveTo(Guid orderId) => PurchaseOrderId = Guard.Required(orderId, "orderId");
}

/// <summary>Mã tiền tệ 3 chữ cái; nhiều tiền tệ, không quy đổi (BR-FIN-02 – chốt 2026-11-11).</summary>
public static partial class Currency
{
    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex Pattern();

    public static string Code(string? code)
    {
        var value = code?.Trim().ToUpperInvariant() ?? "";
        Guard.Against(!Pattern().IsMatch(value), PurchaseErrors.CurrencyInvalid);
        return value;
    }
}

public static class PurchaseErrors
{
    public static readonly Error PartnerInactive = Error.BusinessRule("PUR_PARTNER_INACTIVE", "Đối tác đã ngừng giao dịch.");

    public static readonly Error SupplierInactive = Error.BusinessRule("PUR_SUPPLIER_INACTIVE", "Nhà cung cấp không ở trạng thái giao dịch.");

    public static readonly Error SupplierExists = Error.Conflict("PUR_SUPPLIER_EXISTS", "Đối tác đã có vai trò nhà cung cấp.");

    public static readonly Error CurrencyInvalid = Error.Validation("currencyCode", "Mã tiền tệ gồm 3 chữ cái (vd VND, USD).");

    public static readonly Error AmountNotPositive = Error.Validation("amount", "Số tiền phải lớn hơn 0.");

    public static readonly Error QuantityInvalid = Error.Validation("quantity", "Số lượng/đơn giá/dự toán không âm; dòng nhận phải có số lượng.");

    public static readonly Error RequestNotDraft = Error.Conflict("PUR_REQUEST_NOT_DRAFT", "Nhu cầu đã trình/xử lý: không sửa.");

    public static readonly Error ProjectNotActive = Error.BusinessRule("PUR_PROJECT_NOT_ACTIVE",
        "Dự án chưa được duyệt kế hoạch hoặc đã đóng: không lập nhu cầu mua cho dự án (FR-PRJ-001).");

    public static readonly Error RequestNotApproved = Error.BusinessRule("PUR_REQUEST_NOT_APPROVED",
        "Nhu cầu chưa được duyệt: từ chối, trả bổ sung hoặc nháp không phát sinh báo giá/đơn mua (FR-PUR-002, UAT-066).");

    public static readonly Error RequestNotCancellable = Error.Conflict("PUR_REQUEST_NOT_CANCELLABLE",
        "Chỉ hủy nhu cầu nháp hoặc đã duyệt chưa có đơn mua.");

    public static readonly Error RequestEmpty = Error.BusinessRule("PUR_REQUEST_EMPTY", "Nhu cầu cần ít nhất một dòng có số lượng.");

    public static readonly Error QuotationExpired = Error.BusinessRule("PUR_QUOTATION_EXPIRED", "Báo giá đã hết hiệu lực.");

    public static Error QuotationsRequired(int required, int actual) => Error.BusinessRule("PUR_QUOTATIONS_REQUIRED",
        Texts.F("Chính sách yêu cầu tối thiểu {0} báo giá còn hiệu lực, hiện có {1} (FR-PUR-003).", required, actual));

    public static readonly Error QuotationNotSelected = Error.BusinessRule("PUR_QUOTATION_NOT_SELECTED",
        "Đơn mua theo nhu cầu phải dùng nhà cung cấp và tiền tệ của báo giá đã chọn (FR-PUR-003).");

    public static readonly Error OrderNotDraft = Error.Conflict("PUR_ORDER_NOT_DRAFT",
        "Đơn mua đã duyệt không sửa trực tiếp: lập phiên bản mới và duyệt lại (FR-PUR-004).");

    public static readonly Error OrderNotOpen = Error.Conflict("PUR_ORDER_NOT_OPEN", "Đơn mua không ở phiên bản đang hiệu lực.");

    public static readonly Error OrderNotCancellable = Error.Conflict("PUR_ORDER_NOT_CANCELLABLE",
        "Chỉ hủy đơn mua nháp hoặc đã duyệt chưa có phiếu nhận, nghiệm thu, hóa đơn.");

    public static readonly Error RevisionOpen = Error.Conflict("PUR_REVISION_OPEN", "Đã có phiên bản điều chỉnh nháp của đơn mua này.");

    public static readonly Error OrderEmpty = Error.BusinessRule("PUR_ORDER_EMPTY", "Đơn mua cần ít nhất một dòng có số lượng.");

    public static readonly Error RevisionBelowReceived = Error.BusinessRule("PUR_REVISION_BELOW_RECEIVED",
        "Phiên bản mới không được bỏ dòng hoặc giảm dưới khối lượng/giá trị đã nhận, nghiệm thu.");

    public static readonly Error OverReceipt = Error.BusinessRule("PUR_OVER_RECEIPT",
        "Vượt số lượng/giá trị còn lại của dòng đơn mua (FR-PUR-005).");

    public static readonly Error LineNotInOrder = Error.Validation("purchaseOrderLineId", "Dòng không thuộc phiên bản đang hiệu lực của đơn mua.");

    public static readonly Error ReceiptNotPosted = Error.Conflict("PUR_RECEIPT_NOT_POSTED", "Phiếu nhận/nghiệm thu đã hủy.");

    public static readonly Error ReceiptInvoiced = Error.Conflict("PUR_RECEIPT_INVOICED",
        "Phần đã nhận/nghiệm thu đã được lập hóa đơn: hủy làm giá trị nhận thấp hơn giá trị hóa đơn.");

    public static readonly Error InvoiceDuplicate = Error.Conflict("PUR_INVOICE_DUPLICATE",
        "Nhà cung cấp đã có hóa đơn cùng số (FR-FIN-006 báo trùng trước thanh toán).");

    public static readonly Error InvoiceMismatch = Error.BusinessRule("PUR_INVOICE_ORDER_MISMATCH",
        "Hóa đơn phải cùng nhà cung cấp và tiền tệ với đơn mua đang hiệu lực (BR-PUR-01).");

    public static readonly Error InvoiceNotOpen = Error.Conflict("PUR_INVOICE_NOT_OPEN", "Hóa đơn đã chuyển tài chính hoặc đã hủy.");

    public static readonly Error InvoiceNotOnHold = Error.Conflict("PUR_INVOICE_NOT_ON_HOLD", "Chỉ trình ngoại lệ cho hóa đơn đang bị giữ.");

    public static readonly Error InvoiceNotMatched = Error.Conflict("PUR_INVOICE_NOT_MATCHED", "Hóa đơn chưa đối chiếu đạt.");

    public static readonly Error ItemNotUsable = Error.Validation("itemId", "Vật tư không tồn tại hoặc đã ngừng sử dụng (INV).");

    public static readonly Error WarehouseRequired = Error.Validation("warehouseId",
        "Dòng nhận có vật tư nhập kho: cần chọn kho nhận (FR-PUR-005, chốt 2026-11-12).");
}
