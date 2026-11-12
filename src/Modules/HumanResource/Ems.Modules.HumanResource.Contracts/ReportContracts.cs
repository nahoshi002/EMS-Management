namespace Ems.Modules.HumanResource.Contracts;

/// <summary>
/// Một phòng ban trong báo cáo nhân sự: cơ cấu tại ngày (người công tác chính / kiêm nhiệm tách riêng) và biến động trong kỳ
/// [From, To): phân công chính mới, điều chuyển đến/đi (kết thúc phân công chính ở đơn vị này và bắt đầu ở đơn vị khác cùng ngày),
/// phân công chính kết thúc, kiêm nhiệm bắt đầu/kết thúc (FR-HR-004, thiết kế NAH mục HR "Biến động nhân sự; cơ cấu theo phòng ban").
/// </summary>
public sealed record HrDepartmentReportRow(
    Guid DepartmentId, string? Code, string? Name,
    int PrimaryPeople, int ConcurrentPeople,
    int NewPrimary, int TransfersIn, int PrimaryEnded, int TransfersOut, int ConcurrentStarted, int ConcurrentEnded);

/// <summary>Hồ sơ thiếu (thiết kế NAH mục HR): chưa phát hành (FR-HR-001) hoặc đang hoạt động mà không có phân công chính tại ngày.</summary>
public sealed record IncompleteProfileRow(Guid EmployeeId, string Code, string Name, string Status, IReadOnlyList<string> Reasons);

public sealed record HumanResourceReportTotals(int DistinctPeople, int PrimaryAssignments, int ConcurrentAssignments,
    int Movements, int IncompleteProfiles);

/// <summary>API-HR-06. Mọi con số chỉ gồm nhân viên người xem được thấy theo HR.Employee.Read (FR-SYS-008, FR-IAM-004).</summary>
public sealed record HumanResourceReportDto(DateOnly From, DateOnly To, DateOnly On, HumanResourceReportTotals Totals,
    IReadOnlyList<HrDepartmentReportRow> Departments, IReadOnlyList<IncompleteProfileRow> IncompleteProfiles);
