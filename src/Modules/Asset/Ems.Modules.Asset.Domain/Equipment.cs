using Ems.SharedKernel.Domain;

namespace Ems.Modules.Asset.Domain;

/// <summary>Nhóm thiết bị (FR-EQC-001: yêu cầu giấy đặt theo nhóm). Thuộc tính sinh trong Generated/EquipmentType.g.cs.</summary>
public sealed partial class EquipmentType
{
    public static EquipmentType Create(Guid companyId, string code, string name)
    {
        var type = new EquipmentType { CompanyId = Guard.Required(companyId, "companyId"), PolicyStatus = EquipmentTypePolicyStatus.Active };
        type.Update(code, name);
        return type;
    }

    public bool IsActive => PolicyStatus == EquipmentTypePolicyStatus.Active;

    public void Update(string code, string name)
    {
        Code = Guard.Required(code, "code", 30);
        Name = Guard.Required(name, "name", 200);
    }

    /// <summary>Ngừng dùng thay cho xóa (AGENTS.md quy tắc 10).</summary>
    public void ChangeStatus(EquipmentTypePolicyStatus status) => PolicyStatus = status;
}

/// <summary>
/// Thiết bị cá thể (FR-AST-001, CL07). Hai khía cạnh độc lập (CL07 "bàn giao, kỹ thuật, bảo trì và điều kiện hồ sơ là các khía cạnh riêng"):
/// <code>
/// Vòng đời:  Draft ─(duyệt API-AST-05)→ Active ─(duyệt thanh lý)→ Disposed
/// Kỹ thuật:  Operational ⇄ Faulty ; Operational/Faulty → Under_Maintenance → Operational (xác nhận khôi phục) | Faulty
/// </code>
/// Chỉ Active + Operational mới được cấp phát và đủ điều kiện kỹ thuật (BR-EQC-02). Chặn giao dịch EMS không khóa máy vật lý (D08).
/// </summary>
public sealed partial class Equipment
{
    private static readonly StateMachine<EquipmentLifecycleStatus> Lifecycle = new StateMachine<EquipmentLifecycleStatus>("AST_EQUIPMENT")
        .Allow(EquipmentLifecycleStatus.Draft, EquipmentLifecycleStatus.Active)
        .Allow(EquipmentLifecycleStatus.Active, EquipmentLifecycleStatus.Disposed);

    public static Equipment Create(Guid companyId, Guid typeId, string code, string name, string? model, string? serialNumber, Guid? itemId = null)
    {
        var equipment = new Equipment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            LifecycleStatus = EquipmentLifecycleStatus.Draft,
            TechnicalStatus = EquipmentTechnicalStatus.Operational,
            ItemId = itemId,
        };
        equipment.SetDetails(typeId, code, name, model, serialNumber);
        return equipment;
    }

    public bool IsDraft => LifecycleStatus == EquipmentLifecycleStatus.Draft;
    public bool IsActive => LifecycleStatus == EquipmentLifecycleStatus.Active;
    public bool IsDisposed => LifecycleStatus == EquipmentLifecycleStatus.Disposed;

    /// <summary>Đủ điều kiện kỹ thuật và vòng đời để cấp phát/sử dụng.</summary>
    public bool IsUsable => IsActive && TechnicalStatus == EquipmentTechnicalStatus.Operational;

    /// <summary>API-AST-04. Mã và nhóm chỉ đổi khi còn nháp; thiết bị thanh lý không sửa.</summary>
    public void Update(Guid typeId, string code, string name, string? model, string? serialNumber)
    {
        Guard.Against(IsDisposed, AssetErrors.EquipmentDisposed);
        Guard.Against(!IsDraft && (typeId != TypeId || !string.Equals(code?.Trim(), Code, StringComparison.Ordinal)),
            AssetErrors.EquipmentIdentityLocked);
        SetDetails(typeId, code!, name, model, serialNumber);
    }

    /// <summary>Quy trình thành lập hồ sơ được duyệt (SYS) → Active.</summary>
    public void Activate() => LifecycleStatus = Lifecycle.Move(LifecycleStatus, EquipmentLifecycleStatus.Active);

    /// <summary>FR-AST-006: thanh lý được duyệt → Disposed; hồ sơ cũ vẫn tra cứu.</summary>
    public void MarkDisposed() => LifecycleStatus = Lifecycle.Move(LifecycleStatus, EquipmentLifecycleStatus.Disposed);

    /// <summary>
    /// CL07 <c>Equipment_Change_Technical_Status()</c>. Đặt trạng thái kỹ thuật (báo hỏng, bắt đầu bảo trì, xác nhận khôi phục).
    /// Khôi phục về Operational chỉ khi không còn yêu cầu báo hỏng/bảo trì dang dở – tầng ứng dụng kiểm tra (FR-AST-005).
    /// </summary>
    public void ChangeTechnicalStatus(EquipmentTechnicalStatus status)
    {
        Guard.Against(IsDisposed, AssetErrors.EquipmentDisposed);
        if (status == TechnicalStatus) return; // giữ nguyên (vd báo hỏng thêm khi đã hỏng)
        TechnicalStatus = Technical.Move(TechnicalStatus, status);
    }

    /// <summary>
    /// B7 (rà soát 2026-12-11): đổi tình trạng kỹ thuật bằng tay (ngoài luồng báo hỏng/bảo trì) chỉ giữa Operational ⇄ Faulty.
    /// Under_Maintenance chỉ vào/ra qua yêu cầu bảo trì (bắt đầu → Under_Maintenance; hoàn thành → khôi phục hoặc Faulty – FR-AST-004/005).
    /// </summary>
    public void ChangeTechnicalStatusManually(EquipmentTechnicalStatus status)
    {
        Guard.Against(IsDisposed, AssetErrors.EquipmentDisposed);
        if (status == TechnicalStatus) return;
        TechnicalStatus = Manual.Move(TechnicalStatus, status);
    }

    /// <summary>Sơ đồ kỹ thuật CL07 (xem chú thích lớp): mọi chuyển giữa ba trạng thái qua luồng báo hỏng/bảo trì.</summary>
    private static readonly StateMachine<EquipmentTechnicalStatus> Technical = new StateMachine<EquipmentTechnicalStatus>("AST_EQUIPMENT_TECHNICAL")
        .Allow(EquipmentTechnicalStatus.Operational, EquipmentTechnicalStatus.Faulty, EquipmentTechnicalStatus.Under_Maintenance)
        .Allow(EquipmentTechnicalStatus.Faulty, EquipmentTechnicalStatus.Operational, EquipmentTechnicalStatus.Under_Maintenance)
        .Allow(EquipmentTechnicalStatus.Under_Maintenance, EquipmentTechnicalStatus.Operational, EquipmentTechnicalStatus.Faulty);

    private static readonly StateMachine<EquipmentTechnicalStatus> Manual = new StateMachine<EquipmentTechnicalStatus>("AST_EQUIPMENT_TECHNICAL")
        .Allow(EquipmentTechnicalStatus.Operational, EquipmentTechnicalStatus.Faulty)
        .Allow(EquipmentTechnicalStatus.Faulty, EquipmentTechnicalStatus.Operational);

    /// <summary>BR-INV-02: liên kết vật tư INV (đã kiểm tra tồn tại ở tầng ứng dụng).</summary>
    public void LinkItem(Guid? itemId) => ItemId = itemId;

    private void SetDetails(Guid typeId, string code, string name, string? model, string? serialNumber)
    {
        TypeId = Guard.Required(typeId, "typeId");
        Code = Guard.Required(code, "code", 30);
        Name = Guard.Required(name, "name", 200);
        Model = Guard.Optional(model, "model", 100);
        SerialNumber = Guard.Optional(serialNumber, "serialNumber", 150);
    }
}
