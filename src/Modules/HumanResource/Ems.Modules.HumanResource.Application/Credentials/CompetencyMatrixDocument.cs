using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;

namespace Ems.Modules.HumanResource.Application.Credentials;

/// <summary>API-CER-06 dạng xlsx/pdf/csv (quyết định 2026-11-23): chỉ tiêu đáp ứng + ma trận (mỗi phân công một dòng, mỗi loại bằng cấp một cột).</summary>
public static class CompetencyMatrixDocument
{
    /// <summary>Tên vị trí/đơn vị tra qua ORG (DTO chỉ có mã định danh) – giống màn hình.</summary>
    public static async Task<TabularDocument> BuildAsync(CompetencyMatrixDto matrix, Guid? departmentId, IOrganizationModuleApi organization,
        CancellationToken cancellationToken)
    {
        var positions = await organization.GetPositionsAsync(matrix.Rows.Select(r => r.PositionId).Distinct().ToList(), cancellationToken);
        var notes = new List<string> { $"Tại ngày: {matrix.On:dd/MM/yyyy}", $"Căn cứ: {matrix.Basis} · {ListExportValues.Format(matrix.GeneratedAt, CellKind.DateTime)}" };
        if (departmentId is { } id)
        {
            var departments = await organization.GetDepartmentsAsync([id], cancellationToken);
            notes.Add($"Đơn vị: {(departments.TryGetValue(id, out var d) ? $"{d.Code} – {d.Name}" : id.ToString())}");
        }

        var summary = new DocumentSection("Chỉ tiêu", new ExportTable(["Chỉ tiêu", "Giá trị"],
        [
            ["Đáp ứng", ListExportValues.Format(matrix.Qualified, CellKind.Number)],
            ["Chưa đáp ứng", ListExportValues.Format(matrix.NotQualified, CellKind.Number)],
        ]), [CellKind.Text, CellKind.Number]);

        return new TabularDocument("Ma trận đáp ứng bằng cấp", notes, [summary, Matrix(matrix, positions)]);
    }

    /// <summary>Bảng ma trận (dùng cả cho CSV).</summary>
    public static DocumentSection Matrix(CompetencyMatrixDto matrix, IReadOnlyDictionary<Guid, PositionInfo> positions)
    {
        var typeCodes = matrix.Rows.SelectMany(r => r.Cells.Select(c => c.CredentialTypeCode)).Distinct().ToList();
        var columns = new List<string> { "Mã", "Nhân viên", "Vị trí", "Đáp ứng" };
        columns.AddRange(typeCodes);
        var kinds = columns.Select(_ => CellKind.Text).ToList();
        var rows = matrix.Rows.Select(r =>
        {
            var position = positions.TryGetValue(r.PositionId, out var p) ? $"{p.Code} – {p.Name}" : r.PositionId.ToString();
            var row = new List<string?> { r.EmployeeCode, r.EmployeeName, r.IsPrimary ? position : $"{position} (kiêm nhiệm)", r.Qualified ? "Có" : "Không" };
            row.AddRange(typeCodes.Select(code => r.Cells.FirstOrDefault(c => c.CredentialTypeCode == code) is { } cell
                ? cell.ValidTo is { } to ? $"{StatusLabels.Of(cell.Status)} (đến {to:dd/MM/yyyy})" : StatusLabels.Of(cell.Status)
                : null));
            return (IReadOnlyList<string?>)row;
        }).ToList();
        return new DocumentSection("Ma trận đáp ứng", new ExportTable(columns, rows), kinds);
    }

    public static byte[] Csv(DocumentSection section) =>
        BuildingBlocks.Application.Imports.Csv.Write(new[] { section.Table.Columns.Cast<string?>() }.Concat(section.Table.Rows));
}
