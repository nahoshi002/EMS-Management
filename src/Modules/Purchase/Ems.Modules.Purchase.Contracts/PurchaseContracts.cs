using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Purchase.Contracts;

/// <summary>Thông tin đối tác cho phân hệ khác (FIN, CRM) – trong công ty hiện hành.</summary>
public sealed record PartnerInfo(Guid Id, string Code, string Name, bool IsActive);

/// <summary>Hóa đơn nhà cung cấp đã sinh một đề nghị chi FIN, và khóa cam kết đơn mua (mã phiên bản 1) của nó.</summary>
public sealed record InvoicePayableSource(Guid InvoiceId, Guid PurchaseOrderKey);

/// <summary>API công khai của PUR cho phân hệ khác (gọi chéo chỉ qua Contracts).</summary>
public interface IPurchaseModuleApi
{
    Task<IReadOnlyDictionary<Guid, PartnerInfo>> GetPartnersAsync(IReadOnlyCollection<Guid> partnerIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// FIN hỏi: đề nghị chi có phải do PUR lập từ hóa đơn đã đối chiếu (mã suy ra từ hóa đơn + dòng ngân sách – FinanceKeys)? Null = đề nghị thường.
    /// </summary>
    Task<InvoicePayableSource?> FindInvoicePayableAsync(Guid financeRequestId, Guid partnerId, CancellationToken cancellationToken = default);

    /// <summary>FIN từ chối đề nghị chi lập từ hóa đơn (chốt 2026-11-12): hóa đơn về Matched để PUR hủy hoặc đối chiếu lại. Gọi lại an toàn.</summary>
    Task<Result> ReturnInvoicePayableAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Nhu cầu mua gắn dự án (FR-PRJ-006: tham chiếu nguồn; số tiền tính ở FIN, không cộng lại ở PRJ).</summary>
    Task<IReadOnlyList<ProjectPurchaseRequestInfo>> GetProjectPurchaseRequestsAsync(Guid projectId, CancellationToken cancellationToken = default);

    // ---- Đối tác dùng chung cho CRM (FR-CRM-002: dùng chung thông tin tổ chức, tách vai trò) ----

    Task<IReadOnlyDictionary<Guid, PartnerProfile>> GetPartnerProfilesAsync(IReadOnlyCollection<Guid> partnerIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Đối tác có mã/tên chứa <paramref name="search"/> hoặc đúng mã số thuế (tối đa <paramref name="take"/>) – để danh sách ở phân hệ khác
    /// (khách hàng, công nợ, đề nghị tài chính) tìm theo tên đối tác (ô tìm kiếm, ui-gaps 2026-11-22). Chỉ trả mã đối tác, không trả thông tin.
    /// </summary>
    Task<IReadOnlyList<Guid>> FindPartnerIdsAsync(string search, int take = 500, CancellationToken cancellationToken = default);

    /// <summary>FR-CRM-001: đối tác trùng mã số thuế hoặc email (không phân biệt hoa thường) – cảnh báo hồ sơ trùng.</summary>
    Task<IReadOnlyList<PartnerProfile>> FindPartnersByIdentityAsync(string? taxNumber, string? email, CancellationToken cancellationToken = default);

    /// <summary>Tạo đối tác mới khi lập hồ sơ khách hàng (quyền nghiệp vụ do CRM kiểm tra); mã trùng → 409.</summary>
    Task<Result<PartnerProfile>> CreatePartnerAsync(NewPartner partner, CancellationToken cancellationToken = default);
}

public sealed record PartnerProfile(Guid Id, string Code, string Name, string Type, string? TaxNumber, string? Email, bool IsActive);

public sealed record NewPartner(string Code, string Name, string Type, string? TaxNumber, string? Email);

public sealed record ProjectPurchaseRequestInfo(Guid Id, string Number, string Status);

public sealed record SavePartnerRequest(string Code, string Name, string Type, string? TaxNumber, string? Email);

// ---- Nhà cung cấp (FR-PUR-007) ----

public sealed record CreateSupplierRequest(Guid PartnerId);

/// <summary>Đánh giá: kết luận/điểm, kỳ đánh giá và tài liệu bằng chứng (DOC); người đánh giá ghi Audit_Log.</summary>
public sealed record EvaluateSupplierRequest(string Rating, string Period, Guid EvidenceDocumentId);

public sealed record SupplierViewDto(SupplierDto Supplier, string PartnerCode, string PartnerName) : IVersionedDto
{
    public string RowVersion => Supplier.RowVersion;
}

// ---- Nhu cầu mua, báo giá (FR-PUR-001..003) ----

/// <summary><paramref name="Id"/> null = dòng mới; số lượng 0 = bỏ dòng khỏi nháp.</summary>
public sealed record PurchaseRequestLineInput(Guid? Id, string Description, decimal Quantity, decimal EstimatedAmount, Guid BudgetLineId);

/// <summary>API-PUR-07. <paramref name="ProjectId"/>: dự án đang thực hiện (PRJ).</summary>
public sealed record CreatePurchaseRequestRequest(Guid DepartmentId, Guid? ProjectId, string Number, string Reason, IReadOnlyList<PurchaseRequestLineInput> Lines);

public sealed record UpdatePurchaseRequestRequest(Guid DepartmentId, string Reason, IReadOnlyList<PurchaseRequestLineInput> Lines);

public sealed record PurchaseRequestDetailDto(PurchaseRequestDto Request, IReadOnlyList<PurchaseRequestLineDto> Lines, decimal EstimatedTotal,
    IReadOnlyList<SupplierQuotationDto> Quotations, int RequiredQuotations) : IVersionedDto
{
    public string RowVersion => Request.RowVersion;
}

public sealed record CreateQuotationRequest(Guid PurchaseRequestId, Guid SupplierId, decimal Amount, string CurrencyCode, DateOnly? ValidTo, Guid? DocumentId);

/// <summary>Căn cứ lựa chọn (FR-PUR-003) – lưu Audit_Log.</summary>
public sealed record SelectQuotationRequest(string Reason);

// ---- Đơn mua (FR-PUR-004) ----

/// <summary><paramref name="ItemId"/>: vật tư INV (nhận hàng tự nhập kho, số lượng theo đơn vị cơ sở); trống = dịch vụ/hàng không qua kho.</summary>
public sealed record PurchaseOrderLineInput(string Description, decimal Quantity, decimal UnitPrice, Guid BudgetLineId, Guid? ItemId = null);

/// <summary>API-PUR-02: đơn mua nháp theo nhu cầu đã duyệt và báo giá đã chọn.</summary>
public sealed record CreatePurchaseOrderRequest(string Number, Guid SupplierId, Guid PurchaseRequestId, string CurrencyCode, Guid? ContractDocumentId,
    IReadOnlyList<PurchaseOrderLineInput> Lines);

/// <summary>API-PUR-04: dòng theo mô tả (thêm/sửa; số lượng 0 = bỏ dòng).</summary>
public sealed record UpdatePurchaseOrderRequest(Guid? ContractDocumentId, IReadOnlyList<PurchaseOrderLineInput> Lines);

public sealed record PurchaseOrderLineStatusDto(PurchaseOrderLineDto Line, decimal Value, decimal AcceptedQuantity, decimal RejectedQuantity,
    decimal AcceptedServiceAmount, bool Complete);

public sealed record PurchaseOrderDetailDto(PurchaseOrderDto Order, IReadOnlyList<PurchaseOrderLineStatusDto> Lines, decimal TotalAmount,
    decimal ReceivedAmount, decimal InvoicedAmount) : IVersionedDto
{
    public string RowVersion => Order.RowVersion;
}

// ---- Nhận hàng, nghiệm thu, hóa đơn (FR-PUR-005, 006) ----

/// <summary>Lô/hạn dùng cho dòng có vật tư theo lô/sê-ri (lưu ở INV Stock_Lot – Goods_Receipt_Line không có cột lô).</summary>
/// <param name="EquipmentTypeId">
/// C8 (chốt 2026-12-12): dòng là thiết bị → nhóm thiết bị AST; sau khi ghi phiếu nhận, AST tự tạo mỗi đơn vị nhận đạt một hồ sơ thiết bị nháp
/// liên kết dòng phiếu nhận (số lượng nhận đạt phải là số nguyên). Trống = không tạo hồ sơ thiết bị.
/// </param>
public sealed record GoodsReceiptLineInput(Guid PurchaseOrderLineId, decimal AcceptedQuantity, decimal RejectedQuantity, string? LotNumber = null,
    DateOnly? ExpiryDate = null, Guid? EquipmentTypeId = null);

/// <summary>API-PUR-08: nhận hàng theo dòng đơn mua (ghi nhận ngay). <paramref name="WarehouseId"/>: kho nhận khi có dòng vật tư (nhập kho INV).</summary>
public sealed record PostGoodsReceiptRequest(Guid PurchaseOrderId, DateTimeOffset ReceivedAt, IReadOnlyList<GoodsReceiptLineInput> Lines,
    Guid? WarehouseId = null);

public sealed record GoodsReceiptDetailDto(GoodsReceiptDto Receipt, IReadOnlyList<GoodsReceiptLineDto> Lines) : IVersionedDto
{
    public string RowVersion => Receipt.RowVersion;
}

public sealed record AcceptServiceRequest(Guid PurchaseOrderLineId, decimal AcceptedAmount, Guid DocumentId);

public sealed record CreateSupplierInvoiceRequest(Guid PurchaseOrderId, string Number, DateOnly IssuedDate, decimal Amount, string CurrencyCode);

public sealed record SubmitInvoiceExceptionRequest(string Reason);

/// <summary>Đề nghị chi FIN lập từ hóa đơn và tình trạng chi.</summary>
public sealed record PurchasePayableDto(Guid FinanceRequestId, Guid BudgetLineId, decimal Amount, string Status, decimal PaidAmount);

/// <summary>Kết quả đối chiếu 3 chiều: giá trị đã nhận/nghiệm thu, đã lập hóa đơn trước đó, dung sai áp dụng.</summary>
public sealed record SupplierInvoiceDetailDto(SupplierInvoiceDto Invoice, decimal ReceivedAmount, decimal InvoicedBefore, decimal Tolerance,
    IReadOnlyList<PurchasePayableDto> Payables) : IVersionedDto
{
    public string RowVersion => Invoice.RowVersion;
}

// ---- Báo cáo (FR-PUR-008, API-PUR-06) ----

public sealed record PurchaseReportLineDto(string Description, decimal Quantity, decimal UnitPrice, decimal AcceptedQuantity, decimal AcceptedServiceAmount);

public sealed record PurchaseReportRowDto(Guid? PurchaseRequestId, string? RequestNumber, decimal RequestEstimatedTotal, Guid PurchaseOrderId,
    string OrderNumber, int VersionNumber, string OrderStatus, string SupplierName, string CurrencyCode, decimal OrderedAmount, decimal ReceivedAmount,
    decimal InvoicedAmount, decimal PayableAmount, decimal PaidAmount, IReadOnlyList<PurchaseReportLineDto> Lines,
    IReadOnlyList<PurchasePayableDto> Payables);

public sealed record PurchaseReportDto(DateTimeOffset AsOf, IReadOnlyList<string> CountedStatuses, IReadOnlyList<PurchaseReportRowDto> Rows);
