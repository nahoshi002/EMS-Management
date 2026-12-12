using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Asset.Domain;

/// <summary>
/// Bàn giao, điều chuyển, cho mượn (FR-AST-002, FR-AST-003, ERD07). Khoảng [Start_At, End_At); End_At trống = chưa thu hồi,
/// có giá trị khi tạo = cho mượn có hạn trả. Mọi bàn giao là sử dụng độc quyền (sổ 06 không có cờ dùng chung) nên không được
/// chồng khoảng (FR-AST-003). Biên bản mới không xóa lịch sử cũ (thiết kế NAH M05).
/// <code>Pending_Acceptance ─(người nhận xác nhận)→ Active ─(thu hồi)→ Returned ; Pending_Acceptance → Cancelled</code>
/// </summary>
public sealed partial class EquipmentAssignment
{
    private static readonly StateMachine<EquipmentAssignmentStatus> Transitions = new StateMachine<EquipmentAssignmentStatus>("AST_ASSIGNMENT")
        .Allow(EquipmentAssignmentStatus.Pending_Acceptance, EquipmentAssignmentStatus.Active, EquipmentAssignmentStatus.Cancelled)
        .Allow(EquipmentAssignmentStatus.Active, EquipmentAssignmentStatus.Returned);

    public static EquipmentAssignment Create(Guid companyId, Guid equipmentId, Guid? employeeId, Guid departmentId,
        DateTimeOffset startAt, DateTimeOffset? endAt)
    {
        var period = TimePeriod.Create(startAt, endAt, "endAt");
        return new EquipmentAssignment
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentId = Guard.Required(equipmentId, "equipmentId"),
            EmployeeId = employeeId,
            DepartmentId = Guard.Required(departmentId, "departmentId"),
            StartAt = period.From,
            EndAt = period.To,
            Status = EquipmentAssignmentStatus.Pending_Acceptance,
        };
    }

    public TimePeriod Period => TimePeriod.Create(StartAt, EndAt);

    /// <summary>Bàn giao còn chiếm khoảng thời gian (chưa hủy) – dùng khi kiểm tra chồng lấn.</summary>
    public bool Occupies => Status != EquipmentAssignmentStatus.Cancelled;

    /// <summary>Người giữ thiết bị tại thời điểm <paramref name="at"/> (FR-AST-002): đã xác nhận nhận và khoảng chứa thời điểm.</summary>
    public bool HoldsAt(DateTimeOffset at) =>
        Status is EquipmentAssignmentStatus.Active or EquipmentAssignmentStatus.Returned && Period.Contains(at);

    public void Accept() => Status = Transitions.Move(Status, EquipmentAssignmentStatus.Active);

    public void Cancel() => Status = Transitions.Move(Status, EquipmentAssignmentStatus.Cancelled);

    /// <summary>Thu hồi tại <paramref name="at"/> (không ở tương lai so với <paramref name="now"/>).</summary>
    public void Return(DateTimeOffset at, DateTimeOffset now)
    {
        Guard.Against(at <= StartAt || at > now, AssetErrors.AssignmentReturnInvalid);
        Status = Transitions.Move(Status, EquipmentAssignmentStatus.Returned);
        EndAt = at;
    }
}

public static class AssignmentRules
{
    /// <summary>FR-AST-003: không có hai bàn giao sử dụng độc quyền cùng hiệu lực.</summary>
    public static bool Overlaps(IEnumerable<EquipmentAssignment> existing, TimePeriod candidate, Guid? exceptId = null) =>
        existing.Any(a => a.Occupies && a.Id != exceptId && a.Period.Overlaps(candidate));
}

/// <summary>
/// Bảo trì phòng ngừa (FR-AST-004) và báo hỏng/sửa chữa (FR-AST-005).
/// <code>Open → In_Progress → Completed ; Open → Cancelled</code>
/// Hoàn thành cần kết quả; người xác nhận là người thực hiện lệnh hoàn thành (Updated_By, Audit_Log).
/// Sổ 06 chưa có bảng checklist, vật tư thay thế, chu kỳ bảo trì: lịch kế tiếp chưa tự sinh.
/// </summary>
public sealed partial class MaintenanceRequest
{
    private static readonly StateMachine<MaintenanceRequestStatus> Transitions = new StateMachine<MaintenanceRequestStatus>("AST_MAINTENANCE")
        .Allow(MaintenanceRequestStatus.Open, MaintenanceRequestStatus.In_Progress, MaintenanceRequestStatus.Cancelled)
        .Allow(MaintenanceRequestStatus.In_Progress, MaintenanceRequestStatus.Completed);

    public static MaintenanceRequest Create(Guid companyId, Guid equipmentId, MaintenanceRequestType type, DateOnly? dueDate)
    {
        Guard.Against(type == MaintenanceRequestType.Preventive && dueDate is null, AssetErrors.MaintenanceDueDateRequired);
        return new MaintenanceRequest
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentId = Guard.Required(equipmentId, "equipmentId"),
            Type = type,
            DueDate = dueDate,
            Status = MaintenanceRequestStatus.Open,
        };
    }

    /// <summary>C11: hồ sơ xử lý giấy bị từ chối – Worker báo Quản lý thiết bị.</summary>
    public void RaiseRecertificationOpened(Guid certificateId, string certificateNumber) =>
        Raise(new RecertificationRequested(Id, EquipmentId, certificateId, certificateNumber));

    /// <summary>C10: báo hỏng → báo người đã đặt lịch dùng thiết bị (lịch chưa kết thúc).</summary>
    public void RaiseBookingHoldersAlert(IReadOnlyList<EquipmentBookingHolder> holders)
    {
        if (holders.Count > 0) Raise(new EquipmentBookingsAffected(EquipmentId, "Breakdown_Reported", Id, holders, null));
    }

    /// <summary>Yêu cầu còn giữ thiết bị ở trạng thái dừng: báo hỏng chưa xử lý xong, hoặc đang thực hiện.</summary>
    public bool KeepsEquipmentStopped =>
        Status == MaintenanceRequestStatus.In_Progress
        || (Status == MaintenanceRequestStatus.Open && Type == MaintenanceRequestType.Breakdown);

    public void Start() => Status = Transitions.Move(Status, MaintenanceRequestStatus.In_Progress);

    public void Cancel() => Status = Transitions.Move(Status, MaintenanceRequestStatus.Cancelled);

    public void Complete(string result, decimal? cost)
    {
        Guard.Against(string.IsNullOrWhiteSpace(result), AssetErrors.MaintenanceResultRequired);
        Guard.Against(cost < 0, AssetErrors.CostNegative);
        Status = Transitions.Move(Status, MaintenanceRequestStatus.Completed);
        Result = result.Trim();
        Cost = cost;
    }

    /// <summary>
    /// Trạng thái kỹ thuật của thiết bị sau khi các yêu cầu còn lại được xét (FR-AST-005): còn yêu cầu đang làm → Under_Maintenance;
    /// còn báo hỏng chưa xử lý → Faulty; không còn và đã xác nhận khôi phục → Operational; chưa khôi phục → Faulty.
    /// </summary>
    public static EquipmentTechnicalStatus StatusAfter(IEnumerable<MaintenanceRequest> others, bool restored)
    {
        var list = others.ToList();
        if (list.Any(r => r.Status == MaintenanceRequestStatus.In_Progress)) return EquipmentTechnicalStatus.Under_Maintenance;
        if (list.Any(r => r.KeepsEquipmentStopped)) return EquipmentTechnicalStatus.Faulty;
        return restored ? EquipmentTechnicalStatus.Operational : EquipmentTechnicalStatus.Faulty;
    }
}

/// <summary>
/// Lịch sử dụng thiết bị (SQ06, FR-EQC-010). Chỉ được lưu khi đánh giá Eligible cho cả khoảng; bắt đầu phải đánh giá lại,
/// bị chặn thì lịch giữ Booked để lưu vết (UAT-X-006).
/// <code>Booked ─Start→ In_Use ─Complete→ Completed ; Booked → Cancelled</code>
/// </summary>
public sealed partial class EquipmentBooking
{
    private static readonly StateMachine<EquipmentBookingStatus> Transitions = new StateMachine<EquipmentBookingStatus>("AST_BOOKING")
        .Allow(EquipmentBookingStatus.Booked, EquipmentBookingStatus.In_Use, EquipmentBookingStatus.Cancelled)
        .Allow(EquipmentBookingStatus.In_Use, EquipmentBookingStatus.Completed);

    public static EquipmentBooking Create(Guid companyId, Guid equipmentId, Guid requestedByUserId, DateTimeOffset startAt, DateTimeOffset endAt)
    {
        var period = TimePeriod.Create(startAt, endAt, "endAt");
        return new EquipmentBooking
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentId = Guard.Required(equipmentId, "equipmentId"),
            RequestedByUserId = Guard.Required(requestedByUserId, "requestedByUserId"),
            StartAt = period.From,
            EndAt = period.To!.Value,
            Status = EquipmentBookingStatus.Booked,
        };
    }

    public TimePeriod Period => TimePeriod.Create(StartAt, EndAt);

    /// <summary>Lịch còn giữ chỗ (chưa hủy, chưa kết thúc).</summary>
    public bool Holds => Status is EquipmentBookingStatus.Booked or EquipmentBookingStatus.In_Use;

    /// <summary>Kiểm tra trước khi đánh giá lại lúc bắt đầu: chỉ lịch đang Booked mới bắt đầu được.</summary>
    public void EnsureCanStart() => Guard.Against(!Transitions.CanMove(Status, EquipmentBookingStatus.In_Use),
        Ems.SharedKernel.Results.Error.Conflict("AST_BOOKING_INVALID_STATUS_TRANSITION", Texts.F("Không thể bắt đầu lịch đang ở trạng thái {0}.", Status)));

    /// <summary>CL07 <c>Equipment_Booking_Start()</c> – chỉ gọi sau khi đánh giá lại Eligible.</summary>
    public void Start() => Status = Transitions.Move(Status, EquipmentBookingStatus.In_Use);

    public void Complete() => Status = Transitions.Move(Status, EquipmentBookingStatus.Completed);

    public void Cancel() => Status = Transitions.Move(Status, EquipmentBookingStatus.Cancelled);
}

/// <summary>Lịch dùng chưa kết thúc bị ảnh hưởng và người đặt (C10).</summary>
public sealed record EquipmentBookingHolder(Guid BookingId, Guid RequestedByUserId, DateTimeOffset StartAt, DateTimeOffset EndAt);

/// <summary>
/// C10 (chốt 2026-12-12): thu hồi giấy kiểm định (<c>Certificate_Revoked</c>) hoặc báo hỏng (<c>Breakdown_Reported</c>) → Worker báo người đã đặt lịch.
/// Lịch không tự hủy: lúc bắt đầu vẫn đánh giá lại và bị chặn (SQ06, UAT-X-006/008).
/// </summary>
public sealed record EquipmentBookingsAffected(Guid EquipmentId, string Cause, Guid CauseId, IReadOnlyList<EquipmentBookingHolder> Holders, string? Reason)
    : DomainEvent
{
    public override string? DeduplicationKey => $"{nameof(EquipmentBookingsAffected)}:{Cause}:{CauseId:N}";
}

/// <summary>C11: đã mở hồ sơ xử lý (Maintenance_Request loại Recertification) cho giấy bị từ chối/không chấp nhận.</summary>
public sealed record RecertificationRequested(Guid MaintenanceRequestId, Guid EquipmentId, Guid CertificateId, string CertificateNumber) : DomainEvent
{
    public override string? DeduplicationKey => $"{nameof(RecertificationRequested)}:{MaintenanceRequestId:N}";
}

/// <summary>Nguồn phát sinh hồ sơ thiết bị (C8, liên kết đa loại không FK – AGENTS.md quy tắc 11). Chỉ thêm.</summary>
public sealed partial class EquipmentOrigin : IAppendOnly
{
    public const string GoodsReceiptLine = "Goods_Receipt_Line";

    public static EquipmentOrigin Create(Guid companyId, Guid equipmentId, string sourceType, Guid sourceId, int sequence, Guid? referenceId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentId = Guard.Required(equipmentId, "equipmentId"),
            SourceType = Guard.Required(sourceType, "sourceType", 80),
            SourceId = Guard.Required(sourceId, "sourceId"),
            Sequence = sequence,
            ReferenceId = referenceId,
        };
}
