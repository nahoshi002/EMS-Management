using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.HumanResource.Contracts;

namespace Ems.Modules.HumanResource.Application.Reports;

/// <summary>API-HR-06 dạng xlsx/pdf (quyết định 2026-11-23): chỉ tiêu tổng, cơ cấu và biến động theo đơn vị, hồ sơ thiếu – cùng khối với màn hình.</summary>
public static class HumanResourceReportDocument
{
    public static TabularDocument Build(HumanResourceReportDto report, Guid? departmentId)
    {
        var notes = new List<string>
        {
            $"Kỳ: {report.From:dd/MM/yyyy} – {report.To:dd/MM/yyyy}",
            $"Ngày tham chiếu: {report.On:dd/MM/yyyy}",
        };
        if (departmentId is { } id)
        {
            var d = report.Departments.FirstOrDefault(x => x.DepartmentId == id);
            notes.Add($"Đơn vị: {(d is null ? id.ToString() : Label(d))}");
        }

        var t = report.Totals;
        var summary = Section("Chỉ tiêu tổng", ["Chỉ tiêu", "Giá trị"], [CellKind.Text, CellKind.Number],
        [
            ["Nhân sự (người)", t.DistinctPeople],
            ["Phân công chính", t.PrimaryAssignments],
            ["Kiêm nhiệm", t.ConcurrentAssignments],
            ["Biến động trong kỳ", t.Movements],
            ["Hồ sơ thiếu thông tin", t.IncompleteProfiles],
        ]);

        var n = CellKind.Number;
        var departments = Section("Cơ cấu và biến động theo đơn vị",
            ["Mã đơn vị", "Đơn vị", "Công tác chính (người)", "Kiêm nhiệm (người)", "Phân công chính mới", "Điều chuyển đến", "Phân công chính kết thúc",
                "Điều chuyển đi", "Kiêm nhiệm bắt đầu", "Kiêm nhiệm kết thúc"],
            [CellKind.Text, CellKind.Text, n, n, n, n, n, n, n, n],
            report.Departments.Select(d => new object?[]
            {
                d.Code, d.Name, d.PrimaryPeople, d.ConcurrentPeople, d.NewPrimary, d.TransfersIn, d.PrimaryEnded, d.TransfersOut,
                d.ConcurrentStarted, d.ConcurrentEnded,
            }));

        var incomplete = Section("Hồ sơ thiếu thông tin", ["Mã", "Tên", "Trạng thái", "Còn thiếu"], [CellKind.Text, CellKind.Text, CellKind.Text, CellKind.Text],
            report.IncompleteProfiles.Select(p => new object?[] { p.Code, p.Name, StatusLabels.Of(p.Status), string.Join("; ", p.Reasons) }));

        return new TabularDocument("Báo cáo nhân sự", notes, [summary, departments, incomplete]);
    }

    private static string Label(HrDepartmentReportRow d) => string.Join(" – ", new[] { d.Code, d.Name }.Where(s => !string.IsNullOrEmpty(s)));

    private static DocumentSection Section(string title, IReadOnlyList<string> columns, IReadOnlyList<CellKind> kinds, IEnumerable<object?[]> rows) =>
        new(title, new ExportTable(columns, rows.Select(r => (IReadOnlyList<string?>)r.Select((v, i) => ListExportValues.Format(v, kinds[i])).ToList()).ToList()), kinds);
}
