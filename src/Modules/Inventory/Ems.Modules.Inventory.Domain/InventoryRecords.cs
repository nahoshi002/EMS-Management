using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Inventory.Domain;

/// <summary>
/// Vật tư (FR-INV-001). Đơn vị cơ sở và cách theo dõi (lượng/lô/sê-ri) không đổi khi đã có chứng từ – kiểm tra ở use case
/// ("không đổi ngầm giao dịch đã ghi sổ").
/// </summary>
public sealed partial class Item
{
    public static Item Create(Guid companyId, string code, string name, string baseUnit, ItemTrackingType trackingType) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            Name = Guard.Required(name, "name", 200),
            BaseUnit = Guard.Required(baseUnit, "baseUnit", 30),
            TrackingType = trackingType,
            Status = ItemStatus.Active,
        };

    public bool IsActive => Status == ItemStatus.Active;

    /// <summary>Theo dõi theo lô (Lot) hoặc sê-ri (Serial = lô số lượng 1).</summary>
    public bool UsesLots => TrackingType != ItemTrackingType.Quantity;

    public void Update(string name, string baseUnit, ItemTrackingType trackingType)
    {
        Name = Guard.Required(name, "name", 200);
        BaseUnit = Guard.Required(baseUnit, "baseUnit", 30);
        TrackingType = trackingType;
    }

    public bool IsBaseUnit(string? unit) => string.IsNullOrWhiteSpace(unit) || string.Equals(unit.Trim(), BaseUnit, StringComparison.OrdinalIgnoreCase);

    public void Deactivate() => Status = ItemStatus.Inactive;

    public void Activate() => Status = ItemStatus.Active;
}

/// <summary>Quy đổi đơn vị (FR-INV-001): hệ số dương, có hiệu lực [Từ, Đến]; đổi hệ số = dòng mới từ ngày mới, dòng cũ kết thúc.</summary>
public sealed partial class ItemUnitConversion
{
    public static ItemUnitConversion Create(Guid companyId, Guid itemId, string unit, decimal factor, DateOnly effectiveFrom)
    {
        Guard.Against(factor <= 0, InventoryErrors.FactorNotPositive);
        return new ItemUnitConversion
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ItemId = Guard.Required(itemId, "itemId"),
            Unit = Guard.Required(unit, "unit", 30),
            Factor = factor,
            EffectiveFrom = effectiveFrom,
        };
    }

    public bool Covers(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || date <= EffectiveTo);

    /// <summary>Kết thúc hiệu lực (tính cả ngày <paramref name="lastDay"/>); không lùi trước ngày bắt đầu.</summary>
    public void End(DateOnly lastDay)
    {
        Guard.Against(lastDay < EffectiveFrom.AddDays(-1), InventoryErrors.ConversionPeriodInvalid);
        Guard.Against(EffectiveTo is { } to && to < lastDay, InventoryErrors.ConversionPeriodInvalid);
        EffectiveTo = lastDay;
    }
}

/// <summary>Ngưỡng cảnh báo theo vật tư và kho (FR-INV-007). Trống = không cảnh báo loại đó.</summary>
public sealed partial class ItemWarehouseSetting
{
    public static ItemWarehouseSetting Create(Guid companyId, Guid itemId, Guid warehouseId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ItemId = Guard.Required(itemId, "itemId"),
            WarehouseId = Guard.Required(warehouseId, "warehouseId"),
        };

    public void Set(decimal? minQuantity, int? nearExpiryDays, int? slowMovingDays)
    {
        Guard.Against(minQuantity < 0 || nearExpiryDays < 0 || slowMovingDays < 0, InventoryErrors.ThresholdInvalid);
        MinQuantity = minQuantity;
        NearExpiryDays = nearExpiryDays;
        SlowMovingDays = slowMovingDays;
    }
}

/// <summary>Kho thuộc một đơn vị quản lý (FR-INV-002); quyền thao tác theo kho/đơn vị.</summary>
public sealed partial class Warehouse
{
    public static Warehouse Create(Guid companyId, Guid departmentId, string code, string name) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            DepartmentId = Guard.Required(departmentId, "departmentId"),
            Code = Guard.Required(code, "code", 30),
            Name = Guard.Required(name, "name", 200),
            Status = WarehouseStatus.Active,
        };

    public bool IsActive => Status == WarehouseStatus.Active;

    public void Update(Guid departmentId, string name)
    {
        DepartmentId = Guard.Required(departmentId, "departmentId");
        Name = Guard.Required(name, "name", 200);
    }

    public void Deactivate() => Status = WarehouseStatus.Inactive;

    public void Activate() => Status = WarehouseStatus.Active;
}

/// <summary>
/// Lô (FR-INV-004). Số lô duy nhất theo vật tư; với vật tư sê-ri, số lô là số sê-ri. Hết hạn sau ngày <see cref="StockLot.ExpiryDate"/>
/// (dùng được hết ngày đó) hoặc chất lượng khác Available thì không cấp sử dụng thông thường.
/// </summary>
public sealed partial class StockLot
{
    public static StockLot Create(Guid companyId, Guid itemId, string number, DateOnly? expiryDate) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            ItemId = Guard.Required(itemId, "itemId"),
            Number = Guard.Required(number, "lotNumber", 100),
            ExpiryDate = expiryDate,
            QualityStatus = StockLotQualityStatus.Available,
        };

    public bool IsExpiredOn(DateOnly date) => ExpiryDate is { } expiry && date > expiry;

    /// <summary>BR-INV-01: phần "được phép sử dụng".</summary>
    public bool IsUsableOn(DateOnly date) => QualityStatus == StockLotQualityStatus.Available && !IsExpiredOn(date);

    public void SetQuality(StockLotQualityStatus status) => QualityStatus = status;
}

/// <summary>
/// Số dư vật lý theo kho × vật tư × lô (FR-INV-005). Chỉ đổi qua ghi sổ chứng từ hoặc giữ chỗ, không sửa trực tiếp (FR-INV-006).
/// Dòng lô trống của vật tư theo lô chỉ mang lượng giữ chỗ chưa chỉ định lô.
/// </summary>
public sealed partial class StockBalance
{
    public static StockBalance Create(Guid companyId, Guid warehouseId, Guid itemId, Guid? lotId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            WarehouseId = Guard.Required(warehouseId, "warehouseId"),
            ItemId = Guard.Required(itemId, "itemId"),
            StockLotId = lotId,
        };

    public void Apply(decimal physicalDelta, decimal reservedDelta)
    {
        PhysicalQuantity += physicalDelta;
        ReservedQuantity += reservedDelta;
    }
}

/// <summary>
/// Giữ chỗ cho đơn vị/nghiệp vụ (FR-INV-005). Đã tiêu thụ = tổng dòng xuất đã ghi sổ trỏ tới giữ chỗ (Source_Line_ID);
/// <code>Open ─xuất đủ→ Consumed ; Open ─trả phần còn lại→ Released ; Consumed ─đảo phiếu xuất→ Open</code>
/// </summary>
public sealed partial class StockReservation
{
    /// <summary>Nguồn giữ chỗ: đơn vị nhận (Source_ID = Department_ID) – tiêu hao theo đơn vị (FR-INV-008, chốt 2026-11-12).</summary>
    public const string DepartmentSource = "Department";

    /// <summary>Nguồn giữ chỗ: dự án đang thực hiện (Source_ID = Project_ID) – vật tư theo dự án (FR-INV-008, FR-PRJ-006).</summary>
    public const string ProjectSource = "Project";

    public static StockReservation Create(Guid companyId, Guid warehouseId, Guid itemId, Guid? lotId, decimal quantity, string sourceType, Guid sourceId)
    {
        Guard.Against(quantity <= 0, InventoryErrors.QuantityNotPositive);
        return new StockReservation
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            WarehouseId = Guard.Required(warehouseId, "warehouseId"),
            ItemId = Guard.Required(itemId, "itemId"),
            StockLotId = lotId,
            Quantity = quantity,
            SourceType = Guard.Required(sourceType, "sourceType", 80),
            SourceId = Guard.Required(sourceId, "sourceId"),
            Status = StockReservationStatus.Open,
        };
    }

    public bool IsOpen => Status == StockReservationStatus.Open;

    public void MarkConsumed()
    {
        Guard.Against(!IsOpen, InventoryErrors.ReservationNotOpen);
        Status = StockReservationStatus.Consumed;
    }

    public void Release()
    {
        Guard.Against(!IsOpen, InventoryErrors.ReservationNotOpen);
        Status = StockReservationStatus.Released;
    }

    /// <summary>Phiếu xuất đã tiêu thụ bị đảo: giữ chỗ đã tiêu thụ hết mở lại.</summary>
    public void Reopen()
    {
        if (Status == StockReservationStatus.Consumed) Status = StockReservationStatus.Open;
    }
}

/// <summary>
/// Chứng từ kho (FR-INV-003, CL Stock_Movement_Post). Nháp không đổi tồn; ghi sổ (Posted) cập nhật số dư trong cùng giao dịch (BR-INV-01);
/// đã ghi sổ bất biến, chỉ đảo bằng chứng từ đối ứng.
/// <code>Draft ─ghi sổ→ Posted ─đảo→ Reversed ; Draft → Cancelled</code>
/// </summary>
public sealed partial class StockMovement
{
    public static StockMovement CreateDraft(Guid companyId, StockMovementType type, Guid warehouseId, Guid? destinationWarehouseId, string number,
        DateTimeOffset occurredAt)
    {
        var movement = new StockMovement
        {
            Id = Guid.NewGuid(), // dòng được lập trước khi thêm chứng từ vào DbContext
            CompanyId = Guard.Required(companyId, "companyId"),
            Type = type,
            Number = Guard.Required(number, "number", 50),
            Status = StockMovementStatus.Draft,
        };
        movement.Set(warehouseId, destinationWarehouseId, occurredAt);
        return movement;
    }

    /// <summary>Chứng từ do hệ thống lập (nhận hàng PUR, điều chỉnh kiểm kê, đảo) với định danh xác định trước (chống lập trùng).</summary>
    public static StockMovement CreateSystem(Guid id, Guid companyId, StockMovementType type, Guid warehouseId, Guid? destinationWarehouseId,
        string number, DateTimeOffset occurredAt)
    {
        var movement = CreateDraft(companyId, type, warehouseId, destinationWarehouseId, number, occurredAt);
        movement.Id = Guard.Required(id, "id");
        return movement;
    }

    public bool IsDraft => Status == StockMovementStatus.Draft;

    /// <summary>Có tác động lên tồn (đã ghi sổ, kể cả đã bị đảo – phần đảo nằm ở chứng từ đối ứng).</summary>
    public bool HasEffect => Status is StockMovementStatus.Posted or StockMovementStatus.Reversed;

    public void Set(Guid warehouseId, Guid? destinationWarehouseId, DateTimeOffset occurredAt)
    {
        Guard.Against(!IsDraft, InventoryErrors.MovementNotDraft);
        WarehouseId = Guard.Required(warehouseId, "warehouseId");
        // Chuyển kho bắt buộc kho đích khác kho nguồn; chứng từ đảo mang kho của chứng từ gốc; loại khác không có kho đích.
        var destinationOk = Type switch
        {
            StockMovementType.Transfer => destinationWarehouseId is not null,
            StockMovementType.Reversal => true,
            _ => destinationWarehouseId is null,
        };
        Guard.Against(!destinationOk || destinationWarehouseId == warehouseId, InventoryErrors.TransferWarehousesInvalid);
        DestinationWarehouseId = destinationWarehouseId;
        OccurredAt = occurredAt;
    }

    public void Post()
    {
        Guard.Against(!IsDraft, InventoryErrors.MovementNotDraft);
        Status = StockMovementStatus.Posted;
    }

    public void Cancel()
    {
        Guard.Against(!IsDraft, InventoryErrors.MovementNotDraft);
        Status = StockMovementStatus.Cancelled;
    }

    public void MarkReversed()
    {
        Guard.Against(Status != StockMovementStatus.Posted, InventoryErrors.MovementNotReversible);
        Status = StockMovementStatus.Reversed;
    }
}

/// <summary>
/// Dòng chứng từ theo đơn vị cơ sở (sổ 06) – nhập theo đơn vị giao dịch được quy đổi khi lưu nháp. Số lượng dương, riêng điều chỉnh kiểm kê có dấu.
/// Source_Line_ID: xuất → giữ chỗ; hoàn trả → dòng xuất; đảo → dòng gốc; nhận hàng PUR → dòng phiếu nhận.
/// </summary>
public sealed partial class StockMovementLine
{
    public static StockMovementLine Create(Guid companyId, Guid movementId, Guid itemId, Guid? lotId, decimal quantity, decimal? unitPrice,
        Guid? sourceLineId, bool signed = false)
    {
        Guard.Against(signed ? quantity == 0 : quantity <= 0, InventoryErrors.QuantityNotPositive);
        Guard.Against(unitPrice < 0, InventoryErrors.PriceNegative);
        return new StockMovementLine
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            StockMovementId = Guard.Required(movementId, "movementId"),
            ItemId = Guard.Required(itemId, "itemId"),
            StockLotId = lotId,
            Quantity = quantity,
            UnitPrice = unitPrice,
            SourceLineId = sourceLineId,
        };
    }

    /// <summary>Dòng bỏ khỏi nháp (không xóa cứng): số lượng 0 – không tác động khi ghi sổ.</summary>
    public void Remove() => Quantity = 0;
}

/// <summary>
/// Đợt kiểm kê (FR-INV-006, WF09): lập đợt chụp tồn → đếm → trình SYS → duyệt thì ghi chứng từ điều chỉnh. Trong khi đợt mở, kho không ghi sổ
/// chứng từ khác (cắt số liệu – chốt 2026-11-12).
/// <code>
/// Counting ─trình→ Submitted ─duyệt→ Posted ; Submitted ─từ chối/trả/hủy quy trình→ Counting ; Counting → Cancelled
/// Counting ─không chênh lệch→ Posted (đóng thẳng, không duyệt – C9 chốt 2026-12-12)
/// Submitted ─ghi điều chỉnh lỗi→ Posting_Failed (kho hết cắt số liệu) ─trình lại→ Submitted | → Cancelled   (A9 rà soát 2026-12-11)
/// </code>
/// </summary>
public sealed partial class StockCount
{
    private static readonly StateMachine<StockCountStatus> Machine = new StateMachine<StockCountStatus>("INV_COUNT")
        .Allow(StockCountStatus.Counting, StockCountStatus.Submitted, StockCountStatus.Posted, StockCountStatus.Cancelled)
        .Allow(StockCountStatus.Submitted, StockCountStatus.Counting, StockCountStatus.Posted, StockCountStatus.Posting_Failed)
        .Allow(StockCountStatus.Posting_Failed, StockCountStatus.Submitted, StockCountStatus.Posted, StockCountStatus.Cancelled);

    public static StockCount Create(Guid companyId, Guid warehouseId, string number, DateOnly countDate) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            WarehouseId = Guard.Required(warehouseId, "warehouseId"),
            Number = Guard.Required(number, "number", 50),
            CountDate = countDate,
            Status = StockCountStatus.Counting,
        };

    public bool IsCounting => Status == StockCountStatus.Counting;

    /// <summary>Đợt còn cắt số liệu kho (đang đếm hoặc chờ duyệt).</summary>
    public bool IsOpen => Status is StockCountStatus.Counting or StockCountStatus.Submitted;

    public bool IsPostingFailed => Status == StockCountStatus.Posting_Failed;

    /// <summary>Sửa số đếm, trình (lại), hủy: đang đếm hoặc ghi điều chỉnh lỗi chờ xử lý (A9).</summary>
    public bool IsEditable => Status is StockCountStatus.Counting or StockCountStatus.Posting_Failed;

    public void Submit(Guid? resultDocumentId)
    {
        Guard.Against(!IsEditable, InventoryErrors.CountNotCounting);
        ResultDocumentId = resultDocumentId ?? ResultDocumentId;
        Status = Machine.Move(Status, StockCountStatus.Submitted);
    }

    public void BackToCounting()
    {
        Guard.Against(Status != StockCountStatus.Submitted, InventoryErrors.CountNotSubmitted);
        Status = Machine.Move(Status, StockCountStatus.Counting);
    }

    public void MarkPosted()
    {
        Guard.Against(Status != StockCountStatus.Submitted, InventoryErrors.CountNotSubmitted);
        Status = Machine.Move(Status, StockCountStatus.Posted);
    }

    /// <summary>C9: mọi dòng đã đếm và không chênh lệch → đóng thẳng, không chứng từ điều chỉnh, không quy trình duyệt.</summary>
    public void CloseWithoutVariance(Guid? resultDocumentId)
    {
        Guard.Against(!IsEditable, InventoryErrors.CountNotCounting);
        ResultDocumentId = resultDocumentId ?? ResultDocumentId;
        Status = Machine.Move(Status, StockCountStatus.Posted);
    }

    /// <summary>A9: ghi điều chỉnh sau duyệt bị lỗi → chờ xử lý, kho hết cắt số liệu; lỗi ghi ở Stock_Count_Posting_Error.</summary>
    public StockCountPostingError MarkPostingFailed(string code, string message)
    {
        Guard.Against(Status != StockCountStatus.Submitted, InventoryErrors.CountNotSubmitted);
        Status = Machine.Move(Status, StockCountStatus.Posting_Failed);
        return StockCountPostingError.Create(CompanyId, Id, code, message);
    }

    public void Cancel()
    {
        Guard.Against(!IsEditable, InventoryErrors.CountNotCounting);
        Status = Machine.Move(Status, StockCountStatus.Cancelled);
    }

    /// <summary>B9: sau điều chỉnh, giữ chỗ còn mở vượt tồn thực tế → sự kiện cảnh báo người giữ chỗ và người lập đợt.</summary>
    public void RaiseReservationShortage(IReadOnlyList<StockCountReservationShortageLine> lines, IReadOnlyList<Guid> recipientUserIds) =>
        Raise(new StockCountReservationShortage(Id, WarehouseId, Number, lines, recipientUserIds));

    /// <summary>C9: giá trị chênh lệch gửi Tài chính dạng sự kiện tích hợp (không tự ghi chứng từ kế toán).</summary>
    public void RaiseAdjustmentPosted(Guid movementId, IReadOnlyList<StockCountVarianceLine> lines) =>
        Raise(new StockCountAdjustmentPosted(Id, WarehouseId, Number, CountDate, movementId,
            lines.Where(l => l.Value > 0).Sum(l => l.Value!.Value), -lines.Where(l => l.Value < 0).Sum(l => l.Value!.Value),
            lines.Sum(l => l.Value ?? 0), lines.Any(l => l.Value is null), lines));
}

/// <summary>Lỗi ghi điều chỉnh của đợt kiểm kê (A9) – chỉ thêm, không sửa.</summary>
public sealed partial class StockCountPostingError : IAppendOnly
{
    public static StockCountPostingError Create(Guid companyId, Guid countId, string code, string message) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            StockCountId = Guard.Required(countId, "countId"),
            Code = Guard.Required(code, "code", 100),
            Message = Guard.Required(message.Length > 1000 ? message[..1000] : message, "message", 1000),
        };
}

/// <summary>Dòng chênh lệch có giá trị (C9). <paramref name="UnitPrice"/> null = chưa có giá nhập để định giá.</summary>
public sealed record StockCountVarianceLine(Guid ItemId, Guid? StockLotId, decimal Quantity, decimal? UnitPrice, decimal? Value);

/// <summary>C9 – sự kiện tích hợp cho FIN: giá trị tăng/giảm/thuần của chứng từ điều chỉnh kiểm kê (không tự ghi chứng từ kế toán).</summary>
public sealed record StockCountAdjustmentPosted(Guid StockCountId, Guid WarehouseId, string Number, DateOnly CountDate, Guid StockMovementId,
    decimal IncreaseValue, decimal DecreaseValue, decimal NetValue, bool HasUnpricedLines, IReadOnlyList<StockCountVarianceLine> Lines) : DomainEvent
{
    public override string? DeduplicationKey => $"{nameof(StockCountAdjustmentPosted)}:{StockCountId:N}";
}

/// <summary>Giữ chỗ thiếu hàng sau điều chỉnh (B9): tổng giữ chỗ còn mở vượt tồn vật lý của vật tư/lô.</summary>
public sealed record StockCountReservationShortageLine(Guid ItemId, Guid? StockLotId, decimal PhysicalQuantity, decimal ReservedQuantity,
    IReadOnlyList<Guid> ReservationIds);

public sealed record StockCountReservationShortage(Guid StockCountId, Guid WarehouseId, string Number,
    IReadOnlyList<StockCountReservationShortageLine> Lines, IReadOnlyList<Guid> RecipientUserIds) : DomainEvent
{
    public override string? DeduplicationKey => $"{nameof(StockCountReservationShortage)}:{StockCountId:N}";
}

/// <summary>Dòng kiểm kê (bảng mở rộng NV-06): chênh lệch = số đếm − số hệ thống lúc lập đợt; chênh lệch khác 0 phải có nguyên nhân.</summary>
public sealed partial class StockCountLine
{
    public static StockCountLine Create(Guid companyId, Guid countId, Guid itemId, Guid? lotId, decimal systemQuantity) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            StockCountId = Guard.Required(countId, "countId"),
            ItemId = Guard.Required(itemId, "itemId"),
            StockLotId = lotId,
            SystemQuantity = systemQuantity,
        };

    public decimal? Difference => CountedQuantity is { } counted ? counted - SystemQuantity : null;

    public void Count(decimal counted, string? reason)
    {
        Guard.Against(counted < 0, InventoryErrors.CountedNegative);
        CountedQuantity = counted;
        Reason = Guard.Optional(reason, "reason", 500);
    }
}

public static class InventoryErrors
{
    public static readonly Error FactorNotPositive = Error.Validation("factor", "Hệ số quy đổi phải dương (FR-INV-001).");

    public static readonly Error ConversionPeriodInvalid = Error.Validation("effectiveTo", "Ngày kết thúc quy đổi không hợp lệ.");

    public static readonly Error ConversionOverlap = Error.Conflict("INV_CONVERSION_OVERLAP",
        "Đơn vị đã có quy đổi còn hiệu lực trùng khoảng: kết thúc dòng cũ trước khi thêm hệ số mới.");

    public static Error ConversionMissing(string unit) => Error.BusinessRule("INV_CONVERSION_MISSING",
        Texts.F("Không có quy đổi còn hiệu lực cho đơn vị '{0}' tại ngày chứng từ (FR-INV-001).", unit));

    public static readonly Error ThresholdInvalid = Error.Validation("threshold", "Ngưỡng cảnh báo không âm.");

    public static readonly Error ItemInactive = Error.BusinessRule("INV_ITEM_INACTIVE", "Vật tư đã ngừng sử dụng.");

    public static readonly Error ItemInUse = Error.Conflict("INV_ITEM_IN_USE",
        "Vật tư đã có chứng từ/giữ chỗ/số dư: không đổi đơn vị cơ sở hoặc cách theo dõi (không đổi ngầm giao dịch đã ghi sổ).");

    public static readonly Error WarehouseInactive = Error.BusinessRule("INV_WAREHOUSE_INACTIVE", "Kho đã ngừng sử dụng.");

    public static readonly Error WarehouseCounting = Error.Conflict("INV_WAREHOUSE_COUNTING",
        "Kho đang có đợt kiểm kê mở (đã cắt số liệu): hoàn tất hoặc hủy đợt kiểm kê trước khi ghi sổ (FR-INV-006, WF09).");

    public static readonly Error QuantityNotPositive = Error.Validation("quantity", "Số lượng phải lớn hơn 0.");

    public static readonly Error PriceNegative = Error.Validation("unitPrice", "Đơn giá không âm.");

    public static readonly Error CountedNegative = Error.Validation("countedQuantity", "Số đếm không âm.");

    public static readonly Error LotRequired = Error.Validation("lot", "Vật tư theo lô/sê-ri: dòng phải chỉ rõ lô (FR-INV-004).");

    public static readonly Error LotNotAllowed = Error.Validation("lot", "Vật tư theo lượng không ghi lô.");

    public static readonly Error LotMismatch = Error.Validation("lot", "Lô không thuộc vật tư của dòng.");

    public static readonly Error LotExpiryConflict = Error.Conflict("INV_LOT_EXPIRY_CONFLICT", "Lô đã có hạn dùng khác.");

    public static readonly Error LotNotUsable = Error.BusinessRule("INV_LOT_NOT_USABLE",
        "Lô hết hạn hoặc đang cách ly/không đạt: không cấp sử dụng thông thường (FR-INV-004, BR-INV-01).");

    public static readonly Error SerialQuantity = Error.Validation("quantity", "Vật tư theo sê-ri: mỗi dòng đúng 1 đơn vị một số sê-ri.");

    public static readonly Error SerialInStock = Error.Conflict("INV_SERIAL_IN_STOCK", "Số sê-ri đang có tồn: không nhận trùng.");

    public static readonly Error StockInsufficient = Error.Conflict("INV_STOCK_INSUFFICIENT",
        "Vượt tồn khả dụng (tồn vật lý − giữ chỗ − phần không được phép dùng): mặc định chặn tồn âm (BR-INV-01, FR-INV-005).");

    public static readonly Error StockChangedConcurrently = Error.Conflict("INV_STOCK_CHANGED_CONCURRENTLY",
        "Số dư vừa được giao dịch khác thay đổi: không ghi để tránh xuất vượt tồn, kiểm tra tồn khả dụng và thử lại (UAT-X-017).");

    public static readonly Error MovementNotDraft = Error.Conflict("INV_MOVEMENT_NOT_DRAFT",
        "Chứng từ đã ghi sổ/hủy: không sửa trực tiếp; đảo bằng chứng từ đối ứng (FR-INV-006).");

    public static readonly Error MovementEmpty = Error.BusinessRule("INV_MOVEMENT_EMPTY", "Chứng từ cần ít nhất một dòng có số lượng.");

    public static readonly Error MovementTypeNotAllowed = Error.Validation("type",
        "Chỉ lập trực tiếp phiếu nhận, xuất cấp, hoàn trả, chuyển kho; điều chỉnh đi qua kiểm kê được duyệt, đảo qua lệnh Reverse.");

    public static readonly Error MovementNotReversible = Error.Conflict("INV_MOVEMENT_NOT_REVERSIBLE",
        "Chỉ đảo chứng từ nhận/xuất/hoàn trả/chuyển đã ghi sổ và chưa đảo; điều chỉnh kiểm kê sửa bằng đợt kiểm kê mới.");

    public static readonly Error TransferWarehousesInvalid = Error.Validation("destinationWarehouseId",
        "Chuyển kho cần kho đích khác kho nguồn; loại khác không có kho đích.");

    public static readonly Error ReservationNotOpen = Error.Conflict("INV_RESERVATION_NOT_OPEN", "Giữ chỗ đã tiêu thụ hết hoặc đã trả.");

    public static readonly Error ReservationMismatch = Error.Validation("sourceLineId",
        "Giữ chỗ phải cùng kho, vật tư (và lô nếu giữ theo lô) với dòng xuất.");

    public static readonly Error ReservationExceeded = Error.Conflict("INV_RESERVATION_EXCEEDED", "Xuất vượt phần còn lại của giữ chỗ.");

    public static readonly Error ReservationSourceNotAllowed = Error.Validation("sourceType",
        "Giữ chỗ cho đúng một nguồn: đơn vị (departmentId) hoặc dự án (projectId).");

    public static readonly Error ProjectNotActive = Error.BusinessRule("INV_PROJECT_NOT_ACTIVE",
        "Dự án chưa được duyệt kế hoạch hoặc đã đóng: không giữ chỗ vật tư cho dự án (FR-PRJ-001).");

    public static readonly Error ReturnExceeded = Error.Conflict("INV_RETURN_EXCEEDED", "Hoàn trả vượt số đã xuất của dòng gốc.");

    public static readonly Error ReturnSourceInvalid = Error.Validation("sourceLineId", "Dòng gốc phải là dòng xuất đã ghi sổ cùng vật tư, lô.");

    public static readonly Error CountNotCounting = Error.Conflict("INV_COUNT_NOT_COUNTING", "Đợt kiểm kê không ở trạng thái đang đếm.");

    public static readonly Error CountNotSubmitted = Error.Conflict("INV_COUNT_NOT_SUBMITTED", "Đợt kiểm kê chưa trình duyệt.");

    public static readonly Error CountOpenExists = Error.Conflict("INV_COUNT_OPEN_EXISTS", "Kho đã có đợt kiểm kê đang mở.");

    public static readonly Error CountIncomplete = Error.BusinessRule("INV_COUNT_INCOMPLETE",
        "Mọi dòng phải có số đếm; dòng chênh lệch phải ghi nguyên nhân (FR-INV-006).");

    public static readonly Error CountLineDuplicate = Error.Validation("lines", "Vật tư/lô đã có dòng trong đợt kiểm kê.");

    /// <summary>A9: kho đã có chứng từ ghi sổ sau khi ghi điều chỉnh lỗi – số hệ thống của đợt không còn đúng.</summary>
    public static readonly Error CountStale = Error.Conflict("INV_COUNT_STALE",
        "Kho đã có chứng từ ghi sổ sau khi ghi điều chỉnh lỗi: số hệ thống của đợt không còn đúng. Hủy đợt này và lập đợt kiểm kê mới.");
}
