using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Inventory.Contracts;

/// <summary>Thông tin vật tư cho phân hệ khác (PUR, AST) – trong công ty hiện hành.</summary>
public sealed record ItemInfo(Guid Id, string Code, string Name, string BaseUnit, string TrackingType, bool IsActive);

/// <summary>Dòng nhập kho từ phiếu nhận hàng PUR (số lượng theo đơn vị cơ sở; vật tư theo lô/sê-ri cần số lô).</summary>
public sealed record PurchaseReceiptStockLine(Guid SourceLineId, Guid ItemId, decimal Quantity, decimal UnitPrice, string? LotNumber, DateOnly? ExpiryDate);

/// <summary>
/// Phiếu nhập kho do PUR lập khi ghi nhận nhận hàng (chốt 2026-11-12). <paramref name="MovementId"/> do PUR cấp: gọi lại cùng định danh
/// không lập lần hai.
/// </summary>
public sealed record PurchaseReceiptPosting(Guid MovementId, Guid WarehouseId, string Number, DateTimeOffset OccurredAt,
    IReadOnlyList<PurchaseReceiptStockLine> Lines);

/// <summary>API công khai của INV cho phân hệ khác (gọi chéo chỉ qua Contracts).</summary>
public interface IInventoryModuleApi
{
    Task<IReadOnlyDictionary<Guid, ItemInfo>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>Ghi sổ phiếu nhập kho (Receipt, Posted) cho hàng PUR nhận đạt; 409 khi kho đang kiểm kê/ngừng dùng.</summary>
    Task<Result<Guid>> PostPurchaseReceiptAsync(PurchaseReceiptPosting posting, CancellationToken cancellationToken = default);

    /// <summary>Đảo phiếu nhập của phiếu nhận PUR bị hủy (chứng từ đối ứng); 409 khi hàng đã xuất/giữ chỗ. Gọi lại khi đã đảo: thành công.</summary>
    Task<Result> ReversePurchaseReceiptAsync(Guid movementId, CancellationToken cancellationToken = default);

    /// <summary>
    /// FR-PRJ-006: vật tư xuất cho dự án (xuất trỏ giữ chỗ nguồn Project) trừ hoàn trả, tính cả phần đảo – theo đơn vị cơ sở. Chưa có giá trị tiền
    /// (INV chưa có phương pháp tính giá xuất – chốt 2026-11-12).
    /// </summary>
    Task<IReadOnlyList<ProjectConsumptionLine>> GetProjectConsumptionAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// C9 (chốt 2026-12-12): đối chiếu giá trị chênh lệch kiểm kê đã ghi điều chỉnh trong kỳ [from, to] (ngày giờ Việt Nam) cho Tài chính –
    /// mọi kho của công ty hiện hành, không kiểm tra quyền (phân hệ gọi tự kiểm tra quyền của mình).
    /// </summary>
    Task<StockCountReconciliationDto> GetStockCountReconciliationAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

public sealed record ProjectConsumptionLine(Guid ItemId, string ItemCode, string BaseUnit, decimal IssuedQuantity, decimal ReturnedQuantity);

// ---- Danh mục (FR-INV-001, 002) ----

/// <summary><paramref name="TrackingType"/>: Quantity, Lot, Serial.</summary>
public sealed record SaveItemRequest(string Code, string Name, string BaseUnit, string TrackingType);

public sealed record AddUnitConversionRequest(string Unit, decimal Factor, DateOnly EffectiveFrom);

public sealed record EndUnitConversionRequest(DateOnly LastDay);

public sealed record ItemDetailDto(ItemDto Item, IReadOnlyList<ItemUnitConversionDto> Conversions, bool InUse) : IVersionedDto
{
    public string RowVersion => Item.RowVersion;
}

/// <summary>Ngưỡng FR-INV-007 theo vật tư × kho; trống = không cảnh báo loại đó.</summary>
public sealed record SaveItemWarehouseSettingRequest(Guid ItemId, Guid WarehouseId, decimal? MinQuantity, int? NearExpiryDays, int? SlowMovingDays);

public sealed record SaveWarehouseRequest(Guid DepartmentId, string Code, string Name);

/// <summary><paramref name="QualityStatus"/>: Available, Quarantine, Rejected; lý do ghi Audit_Log.</summary>
public sealed record SetLotQualityRequest(string QualityStatus, string Reason);

// ---- Chứng từ kho (FR-INV-003, API-INV-01..05) ----

/// <summary>
/// Dòng nhập: lô theo <paramref name="StockLotId"/> hoặc <paramref name="LotNumber"/> (phiếu nhận/hoàn trả tạo lô mới nếu chưa có);
/// <paramref name="Unit"/> trống = đơn vị cơ sở, khác thì quy đổi theo hệ số còn hiệu lực tại ngày chứng từ.
/// <paramref name="SourceLineId"/>: xuất → giữ chỗ (Stock_Reservation_ID); hoàn trả → dòng xuất gốc.
/// </summary>
public sealed record StockMovementLineInput(Guid ItemId, decimal Quantity, string? Unit = null, Guid? StockLotId = null, string? LotNumber = null,
    DateOnly? ExpiryDate = null, decimal? UnitPrice = null, Guid? SourceLineId = null);

/// <summary><paramref name="Type"/>: Receipt, Issue, Return, Transfer.</summary>
public sealed record CreateStockMovementRequest(string Type, Guid WarehouseId, Guid? DestinationWarehouseId, string Number, DateTimeOffset OccurredAt,
    IReadOnlyList<StockMovementLineInput> Lines);

/// <summary>Thay toàn bộ dòng của phiếu nháp.</summary>
public sealed record UpdateStockMovementRequest(Guid WarehouseId, Guid? DestinationWarehouseId, DateTimeOffset OccurredAt,
    IReadOnlyList<StockMovementLineInput> Lines);

public sealed record ReverseStockMovementRequest(string Reason);

public sealed record StockMovementDetailDto(StockMovementDto Movement, IReadOnlyList<StockMovementLineDto> Lines, Guid? ReversalId) : IVersionedDto
{
    public string RowVersion => Movement.RowVersion;
}

// ---- Tồn và giữ chỗ (FR-INV-005) ----

/// <summary>Tồn theo kho × vật tư × lô; khả dụng = vật lý − giữ chỗ − phần không được phép dùng (BR-INV-01). Lô gợi ý xuất trước theo hạn dùng.</summary>
public sealed record StockBalanceViewDto(Guid WarehouseId, Guid ItemId, string ItemCode, Guid? StockLotId, string? LotNumber, DateOnly? ExpiryDate,
    string? QualityStatus, decimal PhysicalQuantity, decimal ReservedQuantity, bool Usable, int? IssueOrder);

public sealed record StockItemAvailabilityDto(Guid WarehouseId, Guid ItemId, string ItemCode, string BaseUnit, decimal PhysicalQuantity,
    decimal UnusableQuantity, decimal ReservedQuantity, decimal AvailableQuantity, IReadOnlyList<StockBalanceViewDto> Lots);

/// <summary>
/// Giữ chỗ cho đơn vị nhận (Source_Type = Department, Source_ID = Department_ID) hoặc cho dự án đang thực hiện (Source_Type = Project – FR-INV-008,
/// FR-PRJ-006); nêu đúng một trong hai.
/// </summary>
public sealed record CreateStockReservationRequest(Guid WarehouseId, Guid ItemId, Guid? StockLotId, decimal Quantity, string? Unit, Guid? DepartmentId,
    Guid? ProjectId = null);

public sealed record StockReservationViewDto(StockReservationDto Reservation, decimal ConsumedQuantity, decimal OpenQuantity) : IVersionedDto
{
    public string RowVersion => Reservation.RowVersion;
}

// ---- Kiểm kê (FR-INV-006) ----

public sealed record CreateStockCountRequest(Guid WarehouseId, string Number, DateOnly CountDate);

/// <summary><paramref name="LineId"/> null = dòng phát sinh (vật tư/lô thừa chưa có trong số hệ thống).</summary>
public sealed record StockCountLineInput(Guid? LineId, Guid? ItemId, Guid? StockLotId, string? LotNumber, DateOnly? ExpiryDate, decimal CountedQuantity,
    string? Reason);

public sealed record RecordStockCountRequest(IReadOnlyList<StockCountLineInput> Lines);

public sealed record SubmitStockCountRequest(Guid? ResultDocumentId);

public sealed record StockCountLineViewDto(StockCountLineDto Line, string ItemCode, string? LotNumber, decimal? Difference);

/// <param name="PostingErrors">A9: lỗi ghi điều chỉnh sau duyệt (mới nhất trước) – đợt ở Posting_Failed chờ xử lý rồi trình lại.</param>
public sealed record StockCountDetailDto(StockCountDto Count, IReadOnlyList<StockCountLineViewDto> Lines, Guid? AdjustmentMovementId,
    IReadOnlyList<StockCountPostingErrorDto>? PostingErrors = null) : IVersionedDto
{
    public string RowVersion => Count.RowVersion;
}

// ---- Đối chiếu chênh lệch kiểm kê cho Tài chính (C9 chốt 2026-12-12: sự kiện + báo cáo đối chiếu, không tự ghi chứng từ) ----

/// <summary>Dòng chênh lệch đã ghi điều chỉnh: số lượng có dấu, đơn giá định giá (bình quân giá nhập đã ghi sổ của vật tư), giá trị.</summary>
public sealed record StockCountVarianceLineDto(Guid ItemId, string ItemCode, string BaseUnit, Guid? StockLotId, string? LotNumber, decimal Quantity,
    decimal? UnitPrice, decimal? Value);

/// <summary>Một đợt kiểm kê đã ghi điều chỉnh trong kỳ; <paramref name="HasUnpricedLines"/> = có dòng chưa định giá được (cần đối chiếu tay).</summary>
public sealed record StockCountReconciliationRowDto(Guid StockCountId, string Number, DateOnly CountDate, Guid WarehouseId, string WarehouseCode,
    Guid StockMovementId, string MovementNumber, DateTimeOffset PostedAt, decimal IncreaseValue, decimal DecreaseValue, decimal NetValue,
    bool HasUnpricedLines, IReadOnlyList<StockCountVarianceLineDto> Lines);

/// <summary>Báo cáo đối chiếu chênh lệch kiểm kê kỳ [From, To] (ngày ghi điều chỉnh, giờ Việt Nam).</summary>
public sealed record StockCountReconciliationDto(DateOnly From, DateOnly To, IReadOnlyList<StockCountReconciliationRowDto> Counts,
    decimal IncreaseValue, decimal DecreaseValue, decimal NetValue);

// ---- Báo cáo (FR-INV-007, 008, API-INV-06) ----

/// <summary>Nhập xuất tồn theo đơn vị cơ sở: đầu kỳ + nhập − xuất = cuối kỳ; giá trị nhập theo đơn giá nhập (chưa tính giá vốn).</summary>
public sealed record StockLedgerRowDto(Guid WarehouseId, string WarehouseCode, Guid ItemId, string ItemCode, string BaseUnit, decimal Opening,
    decimal Inbound, decimal Outbound, decimal Closing, decimal InboundValue, decimal? CurrentPhysical);

/// <summary>Tiêu hao theo đơn vị nhận (qua giữ chỗ Department); <paramref name="DepartmentId"/> null = xuất không gắn đơn vị.</summary>
public sealed record ConsumptionRowDto(Guid? DepartmentId, Guid ItemId, string ItemCode, string BaseUnit, decimal Issued, decimal Returned, decimal Net);

public sealed record StockReportDto(DateOnly From, DateOnly To, DateTimeOffset AsOf, IReadOnlyList<StockLedgerRowDto> Rows,
    IReadOnlyList<ConsumptionRowDto> Consumption);

/// <summary>Cảnh báo FR-INV-007: Below_Minimum, Near_Expiry, Expired, Slow_Moving – ghi rõ ngày tham chiếu và ngưỡng.</summary>
public sealed record StockAlertDto(string Kind, Guid WarehouseId, Guid ItemId, string ItemCode, Guid? StockLotId, string? LotNumber, decimal Quantity,
    string Detail);

public sealed record StockAlertReportDto(DateOnly ReferenceDate, IReadOnlyList<StockAlertDto> Alerts);
