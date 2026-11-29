using System.Text;
using ClosedXML.Excel;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Infrastructure.Documents;
using Ems.Modules.Customers.Application;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Platform.Application.Exports;
using Ems.Modules.Platform.Application.Imports;
using Ems.Modules.Security.Application.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Tệp Office (quyết định chủ dự án 2026-11-23): danh sách xuất xlsx do máy chủ dựng từ CHÍNH truy vấn danh sách (cùng quyền/phạm vi – FR-SYS-006,
/// FR-IAM-004), có nhật ký (FR-SYS-007); báo cáo pdf; nhập xlsx theo mẫu tải về, tệp lỗi xlsx.
/// </summary>
public sealed class OfficeFileTests : IDisposable
{
    private readonly TestApp _app = new();
    private readonly ClosedXmlSpreadsheetReader _reader = new();
    private readonly OfficeDocumentWriter _writer = new(Options.Create(new PdfFontOptions()));

    private async Task<Guid> SeedCustomerAsync(string code, string name)
    {
        var owner = (await _app.Send(new CreateEmployeeCommand($"E{code}", $"Phụ trách {code}", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateUserCommand($"u{code}".ToLowerInvariant(), "Employee", owner, null));
        var id = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest(code, name, "Individual", null, null), owner, "VIP", false))).Value.Customer.Id;
        await _app.ApproveAsync("Customer", id);
        return id;
    }

    [Fact]
    public async Task List_export_xlsx_reruns_the_list_query_with_filters_vietnamese_headers_and_status_labels()
    {
        await SeedCustomerAsync("KH01", "Nguyễn Văn Khách");
        await SeedCustomerAsync("KH02", "Công ty Bình An");

        var result = await _app.Send(new ExportDataQuery("Customer", new Dictionary<string, string?> { ["Search"] = "Bình" }, ExportFormat.Xlsx));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        Assert.EndsWith(".xlsx", result.Value.FileName);
        Assert.Equal(1, result.Value.Rows);

        var rows = _reader.ReadFirstSheet(new MemoryStream(result.Value.Content));
        // Thể thức văn bản "DANH SÁCH" (NĐ 30/2020 – yêu cầu 2026-11-28): quốc hiệu ở phần đầu, tên loại + trích yếu tiếng Việt, cột STT trước dữ liệu.
        var cells = rows.SelectMany(r => r.Fields).ToList();
        Assert.Contains("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", cells);
        Assert.Contains("DANH SÁCH", cells);
        Assert.Contains("Khách hàng", cells);
        Assert.Contains(rows, r => r.Fields[0] == "Bộ lọc: Search = Bình");
        var header = rows.Single(r => r.Fields[0] == "STT");
        Assert.Equal(["STT", "Mã", "Khách hàng", "Nhóm khách hàng", "Người phụ trách", "Trạng thái", "Ngày tạo"], header.Fields);
        var data = rows.SkipWhile(r => r.Fields[0] != "STT").Skip(1).First();
        Assert.Equal(("1", "KH02", "Công ty Bình An", "VIP", "Đang hoạt động"), (data.Fields[0], data.Fields[1], data.Fields[2], data.Fields[3], data.Fields[5]));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", data.Fields[6]); // ô ngày thật (đọc lại thành yyyy-MM-dd)

        // FR-SYS-007: nhật ký xuất có định dạng.
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Export" && a.ResourceType == "Export:Customer" && a.BeforeAfter!.Contains("Xlsx"))));
    }

    [Fact]
    public async Task List_export_follows_the_list_permission_and_rejects_unknown_filters()
    {
        await SeedCustomerAsync("KH01", "Khách A");
        Assert.Equal("EXPORT_FILTER_INVALID", (await _app.Send(new ExportDataQuery("Customer", new Dictionary<string, string?> { ["Hack"] = "1" }, ExportFormat.Xlsx))).Error.Code);
        Assert.Equal("EXPORT_FILTER_INVALID", (await _app.Send(new ExportDataQuery("Customer", new Dictionary<string, string?> { ["Status"] = "Khong_Co" }, ExportFormat.Xlsx))).Error.Code);
        _app.Permissions.Denied.Add(CustomerPermissions.CustomerRead);
        Assert.Equal(Ems.BuildingBlocks.Application.Errors.CommonErrors.Forbidden.Code, (await _app.Send(new ExportDataQuery("Customer", new Dictionary<string, string?>(), ExportFormat.Xlsx))).Error.Code);
        Assert.DoesNotContain((await _app.Send(new ListExportTypesQuery())).Value, t => t.Type == "Customer");
    }

    [Fact]
    public void Xlsx_text_cells_never_become_formulas_and_numbers_dates_keep_their_type()
    {
        var table = new ExportTable(["Chữ", "Số", "Ngày"], [["=HYPERLINK(\"http://x\")", "1234567.5", "2026-11-23"], ["0012", "", ""]]);
        var bytes = _writer.Write(new TabularDocument("Thử", [], [new DocumentSection("Thử", table, [CellKind.Text, CellKind.Number, CellKind.Date])]), ExportFormat.Xlsx);
        using var book = new XLWorkbook(new MemoryStream(bytes));
        var sheet = book.Worksheet(1);
        var header = sheet.RowsUsed().First(r => r.Cell(1).GetString() == "Chữ").RowNumber();
        Assert.False(sheet.Cell(header + 1, 1).HasFormula);
        Assert.Equal("=HYPERLINK(\"http://x\")", sheet.Cell(header + 1, 1).GetString());
        Assert.Equal(1234567.5, sheet.Cell(header + 1, 2).GetDouble());
        Assert.Equal(new DateTime(2026, 11, 23), sheet.Cell(header + 1, 3).GetDateTime());
        Assert.Equal("0012", sheet.Cell(header + 2, 1).GetString()); // số 0 đầu mã giữ nguyên
    }

    private static ReportHeader Header(DateOnly date) => new("SỞ Y TẾ HÀ NỘI", "Bệnh viện Hữu Nghị", "BVHN", "Hà Nội", date, ReportDocumentTypes.Report, "BC",
        ["Ban Giám đốc", "Lưu: VT"], "Nguyễn Văn Lập", "KT. GIÁM ĐỐC", "PHÓ GIÁM ĐỐC");

    [Fact]
    public void Administrative_xlsx_has_the_nd30_header_abstract_stt_table_and_signature_block()
    {
        var doc = new TabularDocument("Báo cáo nhân sự", ["Kỳ: 01/01/2026 – 05/01/2026"],
            [new DocumentSection("Theo khoa", new ExportTable(["Khoa", "Số người"], [["Nội", "12"], ["Ngoại", "8"]]), [CellKind.Text, CellKind.Number])])
        { Header = Header(new DateOnly(2026, 1, 5)) };

        var cells = _reader.ReadFirstSheet(new MemoryStream(_writer.Write(doc, ExportFormat.Xlsx))).SelectMany(r => r.Fields).ToList();
        // Phần đầu: cơ quan chủ quản + cơ quan viết hoa; quốc hiệu, tiêu ngữ; số, ký hiệu; địa danh, ngày (ngày < 10 và tháng 1, 2 có số 0 – NĐ 30/2020).
        Assert.Contains("SỞ Y TẾ HÀ NỘI", cells);
        Assert.Contains("BỆNH VIỆN HỮU NGHỊ", cells);
        Assert.Contains("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", cells);
        Assert.Contains("Độc lập - Tự do - Hạnh phúc", cells);
        Assert.Contains(cells, c => c.StartsWith("Số:") && c.EndsWith("/BC-BVHN"));
        Assert.Contains("Hà Nội, ngày 05 tháng 01 năm 2026", cells);
        // Tên loại + trích yếu (bỏ "Báo cáo" đã là tên loại), bảng có STT, khối ký người lập + thủ trưởng.
        Assert.Contains("BÁO CÁO", cells);
        Assert.Contains("Nhân sự", cells);
        Assert.Contains("STT", cells);
        Assert.Contains("Nơi nhận:", cells);
        Assert.Contains("NGƯỜI LẬP BIỂU", cells);
        Assert.Contains("Nguyễn Văn Lập", cells);
        Assert.Contains(cells, c => c.Contains("KT. GIÁM ĐỐC") && c.Contains("PHÓ GIÁM ĐỐC")); // thẩm quyền ký + chức vụ cùng một ô, xuống dòng
    }

    [Fact]
    public void Administrative_xlsx_uses_a4_with_nd30_margins_and_times_new_roman()
    {
        var doc = new TabularDocument("Báo cáo thử", [], [new DocumentSection("Phần", new ExportTable(["A"], [["1"]]))]) { Header = Header(new DateOnly(2026, 11, 28)) };
        using var book = new XLWorkbook(new MemoryStream(_writer.Write(doc, ExportFormat.Xlsx)));
        var sheet = book.Worksheets.First();
        Assert.Equal(XLPaperSize.A4Paper, sheet.PageSetup.PaperSize);
        // Lề trên 20, dưới 20, trái 30, phải 15 mm (inch trong OpenXML).
        Assert.Equal(20 / 25.4, sheet.PageSetup.Margins.Top, 2);
        Assert.Equal(20 / 25.4, sheet.PageSetup.Margins.Bottom, 2);
        Assert.Equal(30 / 25.4, sheet.PageSetup.Margins.Left, 2);
        Assert.Equal(15 / 25.4, sheet.PageSetup.Margins.Right, 2);
        Assert.Equal("Times New Roman", sheet.Style.Font.FontName);
        Assert.Contains("28 tháng 11 năm 2026", string.Join("|", sheet.CellsUsed().Select(c => c.GetString())));
    }

    [Fact]
    public void Administrative_pdf_renders_with_header_and_signature_block()
    {
        var doc = new TabularDocument("Báo cáo nhân sự", ["Kỳ: 11/2026"],
            [new DocumentSection("Rộng", new ExportTable(["A", "B", "C", "D", "E", "F", "G", "H"], [["1", "2", "3", "4", "5", "6", "7", "8"]]))])
        { Header = Header(new DateOnly(2026, 11, 28)) };
        var bytes = _writer.Write(doc, ExportFormat.Pdf);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 1000);
    }

    [Fact]
    public void Pdf_renders_vietnamese_tables_with_several_sections()
    {
        var doc = new TabularDocument("Báo cáo thử – Tiếng Việt có dấu", ["Kỳ: 01/11/2026 – 30/11/2026"],
        [
            new DocumentSection("Theo trạng thái", new ExportTable(["Trạng thái", "Số lượng"], [["Đang hoạt động", "12"], ["Ngừng sử dụng", "3"]]),
                [CellKind.Text, CellKind.Number]),
            new DocumentSection("Trống", new ExportTable(["A"], [])),
        ]);
        var bytes = _writer.Write(doc, ExportFormat.Pdf);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 1000);
    }

    [Fact]
    public async Task Import_accepts_the_xlsx_template_and_returns_an_xlsx_error_file()
    {
        var template = (await _app.Send(new GetImportTemplateQuery("Employee", ExportFormat.Xlsx))).Value;
        using var book = new XLWorkbook(new MemoryStream(template));
        Assert.Equal(["Dữ liệu", "Hướng dẫn"], book.Worksheets.Select(w => w.Name));
        var sheet = book.Worksheet("Dữ liệu");
        var columns = sheet.Row(1).CellsUsed().Select(c => c.GetString()).ToList();
        Assert.Equal("Employee_Code", columns[0]);
        Assert.True(sheet.Cell(1, 1).HasComment);
        int Col(string name) => columns.IndexOf(name) + 1;
        sheet.Cell(2, Col("Employee_Code")).SetValue("NV01");
        sheet.Cell(2, Col("Employee_Name")).SetValue("Nguyễn Văn An");
        sheet.Cell(2, Col("Employee_Birth_Date")).SetValue(new DateTime(1990, 5, 1)); // ô ngày thật trong Excel
        sheet.Cell(3, Col("Employee_Name")).SetValue("Thiếu mã");
        using var filled = new MemoryStream();
        book.SaveAs(filled);

        var result = await _app.Send(new ValidateImportCommand("Employee", new MemoryStream(filled.ToArray())));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        Assert.True(result.Value.ValidRows == 1, string.Join(" | ", result.Value.Errors.Select(e => $"{e.LineNumber}: {string.Join(";", e.Errors)}")));
        Assert.Equal((2, 1), (result.Value.Batch.RowsTotal, result.Value.ValidRows));
        Assert.Equal(3, Assert.Single(result.Value.Errors).LineNumber); // số dòng theo Excel

        var errors = (await _app.Send(new DownloadImportErrorsQuery(result.Value.Batch.Id))).Value;
        Assert.True(errors.IsXlsx);
        var rows = _reader.ReadFirstSheet(errors.Content);
        var header = rows.Single(r => r.Fields[0] == "Dòng");
        Assert.Equal("Lỗi", header.Fields[^1]);
        Assert.Equal("3", rows.Last().Fields[0]);

        var commit = await _app.Send(new CommitImportCommand(result.Value.Batch.Id, Convert.FromBase64String(result.Value.Batch.RowVersion),
            new MemoryStream(filled.ToArray())));
        Assert.True(commit.IsSuccess, commit.IsFailure ? commit.Error.Message : null);
        var employee = await _app.Hr(db => db.Employees.SingleAsync(e => e.Code == "NV01"));
        Assert.Equal(new DateOnly(1990, 5, 1), employee.BirthDate);
    }

    [Fact]
    public async Task Import_rejects_files_that_are_neither_xlsx_nor_utf8_csv()
    {
        var broken = new byte[] { 0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4, 5, 6 }; // chữ ký zip nhưng hỏng
        var result = await _app.Send(new ValidateImportCommand("Employee", new MemoryStream(broken)));
        Assert.True(result.IsFailure);
        Assert.Contains("xlsx", result.Error.Message);
    }

    public void Dispose() => _app.Dispose();
}
