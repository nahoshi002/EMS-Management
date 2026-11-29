using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Organization.Contracts;

namespace Ems.Modules.Organization.Application.Departments;

/// <summary>API-ORG-06 dạng xlsx/pdf (quyết định 2026-11-23): chỉ tiêu tổng, đơn vị, vị trí (định biên so với đang giữ).</summary>
public static class OrganizationReportDocument
{
    public static TabularDocument Build(OrganizationReportDto report, Guid? departmentId)
    {
        var codes = report.Departments.ToDictionary(d => d.Id, d => $"{d.Code} – {d.Name}");
        var notes = new List<string> { $"Ngày tham chiếu: {report.On:dd/MM/yyyy}" };
        if (departmentId is { } id) notes.Add($"Đơn vị: {codes.GetValueOrDefault(id, id.ToString())}");
        if (!report.PeopleInScope) notes.Add("Không có quyền xem nhân sự: các cột số người để trống.");

        var t = report.Totals;
        var n = CellKind.Number;
        var summary = Section("Chỉ tiêu tổng", ["Chỉ tiêu", "Giá trị"], [CellKind.Text, n],
        [
            ["Số đơn vị", t.Departments],
            ["Số vị trí", t.Positions],
            ["Tổng định biên", t.PlannedHeadcount],
            ["Đơn vị thiếu người phụ trách", t.DepartmentsMissingManager],
            ["Nhân sự (người)", t.DistinctPeople],
            ["Phân công chính", t.PrimaryAssignments],
            ["Kiêm nhiệm", t.ConcurrentAssignments],
        ]);

        var departments = Section("Đơn vị",
            ["Mã", "Tên", "Đơn vị cấp trên", "Cấp", "Trạng thái", "Thiếu người phụ trách", "Công tác chính (người)", "Kiêm nhiệm (người)"],
            [CellKind.Text, CellKind.Text, CellKind.Text, n, CellKind.Text, CellKind.Text, n, n],
            report.Departments.Select(d => new object?[]
            {
                d.Code, d.Name, d.ParentDepartmentId is { } p ? codes.GetValueOrDefault(p, p.ToString()) : null, d.Level, StatusLabels.Of(d.Status),
                d.MissingManager, d.PrimaryPeople, d.ConcurrentPeople,
            }));

        var positions = Section("Vị trí – định biên",
            ["Đơn vị", "Mã", "Tên", "Trạng thái", "Định biên", "Đang giữ", "Chênh lệch"],
            [CellKind.Text, CellKind.Text, CellKind.Text, CellKind.Text, n, n, n],
            report.Departments.SelectMany(d => d.Positions.Select(p => new object?[]
            {
                $"{d.Code} – {d.Name}", p.Code, p.Name, StatusLabels.Of(p.Status), p.Headcount, p.Holders, p.Gap,
            })));

        return new TabularDocument("Báo cáo tổ chức", notes, [summary, departments, positions]);
    }

    private static DocumentSection Section(string title, IReadOnlyList<string> columns, IReadOnlyList<CellKind> kinds, IEnumerable<object?[]> rows) =>
        new(title, new ExportTable(columns, rows.Select(r => (IReadOnlyList<string?>)r.Select((v, i) => ListExportValues.Format(v, kinds[i])).ToList()).ToList()), kinds);
}
