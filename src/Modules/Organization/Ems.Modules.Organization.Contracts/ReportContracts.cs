namespace Ems.Modules.Organization.Contracts;

/// <summary>
/// Vị trí trong báo cáo tổ chức: định biên (Position_Headcount) so với số người đang giữ tại ngày tham chiếu (FR-ORG-004).
/// <paramref name="Holders"/>, <paramref name="Gap"/> = null khi người xem không có quyền xem nhân sự.
/// <paramref name="Gap"/> &lt; 0 là thiếu người, &gt; 0 là vượt định biên.
/// </summary>
public sealed record PositionReportRow(Guid Id, string Code, string Name, string Status, int Headcount, int? Holders, int? Gap);

/// <summary>
/// Một đơn vị tại ngày tham chiếu (FR-ORG-008): số người công tác chính và số người kiêm nhiệm tách riêng;
/// <paramref name="MissingManager"/> – báo cáo "thiếu người phụ trách" (thiết kế NAH mục ORG).
/// </summary>
public sealed record DepartmentReportRow(
    Guid Id, string Code, string Name, Guid? ParentDepartmentId, int Level, string Status,
    Guid? ManagerEmployeeId, bool MissingManager, int? PrimaryPeople, int? ConcurrentPeople,
    IReadOnlyList<PositionReportRow> Positions);

/// <summary>
/// <paramref name="DistinctPeople"/> (số người, mỗi người một lần) và <paramref name="PrimaryAssignments"/> +
/// <paramref name="ConcurrentAssignments"/> (số vị trí đang được giữ) trình bày riêng để không đếm trùng người kiêm nhiệm.
/// </summary>
public sealed record OrganizationReportTotals(
    int Departments, int Positions, int PlannedHeadcount, int DepartmentsMissingManager,
    int? DistinctPeople, int? PrimaryAssignments, int? ConcurrentAssignments);

/// <summary>API-ORG-06. <paramref name="PeopleInScope"/> = false: người xem không có quyền nhân sự, các cột số người để trống.</summary>
public sealed record OrganizationReportDto(DateOnly On, bool PeopleInScope, OrganizationReportTotals Totals,
    IReadOnlyList<DepartmentReportRow> Departments);
