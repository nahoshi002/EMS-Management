using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Imports;
using Microsoft.Extensions.Options;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace Ems.BuildingBlocks.Infrastructure.Documents;

/// <summary>Cấu hình "Documents:Pdf": tệp phông TTF có tiếng Việt (thường và đậm). Trống → tìm phông hệ thống (DejaVu Sans trên Linux, Arial trên Windows).</summary>
public sealed class PdfFontOptions
{
    public const string SectionName = "Documents:Pdf";

    public string? RegularFontPath { get; set; }

    public string? BoldFontPath { get; set; }

    /// <summary>Số dòng tối đa mỗi bảng trong PDF (PDF dùng để in/đọc; dữ liệu lớn dùng xlsx).</summary>
    public int MaxRowsPerTable { get; set; } = 5_000;
}

/// <summary>
/// Dựng xlsx (ClosedXML – MIT) và pdf (PDFsharp-MigraDoc – MIT) từ tài liệu bảng (quyết định 2026-11-23). xlsx: mỗi phần một trang tính, tiêu đề +
/// ghi chú, hàng tiêu đề cố định, lọc tự động; ô chữ ghi dạng chữ (không bao giờ thành công thức). pdf: khổ A4 ngang, bảng lặp tiêu đề mỗi trang.
/// </summary>
public sealed class OfficeDocumentWriter(IOptions<PdfFontOptions> fonts) : ITabularDocumentWriter
{
    public byte[] Write(TabularDocument document, ExportFormat format) => format switch
    {
        ExportFormat.Xlsx => Xlsx(document),
        ExportFormat.Pdf => Pdf(document),
        _ => CsvOf(document),
    };

    private static byte[] CsvOf(TabularDocument document)
    {
        var rows = new List<IEnumerable<string?>>();
        foreach (var section in document.Sections)
        {
            if (document.Sections.Count > 1)
            {
                if (rows.Count > 0) rows.Add([""]);
                rows.Add([section.Title]);
            }
            rows.Add(section.Table.Columns);
            rows.AddRange(section.Table.Rows);
        }
        return Csv.Write(rows);
    }

    // ---- xlsx ----

    private static byte[] Xlsx(TabularDocument document)
    {
        using var workbook = new XLWorkbook();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in document.Sections.DefaultIfEmpty(new DocumentSection(document.Title, new ExportTable([], []))))
        {
            var sheet = workbook.Worksheets.Add(SheetName(section.Title, names));
            var row = 1;
            sheet.Cell(row, 1).SetValue(document.Sections.Count > 1 ? $"{document.Title} – {section.Title}" : document.Title);
            sheet.Cell(row, 1).Style.Font.SetBold().Font.SetFontSize(14);
            foreach (var note in document.Notes) sheet.Cell(++row, 1).SetValue(note);
            row += 2;
            var header = row;
            var columns = section.Table.Columns;
            for (var c = 0; c < columns.Count; c++) sheet.Cell(header, c + 1).SetValue(columns[c]);
            if (columns.Count > 0)
            {
                var headerRange = sheet.Range(header, 1, header, columns.Count);
                headerRange.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCE6F1"))
                    .Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
            }
            foreach (var values in section.Table.Rows)
            {
                row++;
                for (var c = 0; c < columns.Count && c < values.Count; c++)
                    SetCell(sheet.Cell(row, c + 1), values[c], section.Kinds is { } kinds && c < kinds.Count ? kinds[c] : CellKind.Text);
            }
            if (columns.Count > 0)
            {
                sheet.SheetView.FreezeRows(header);
                if (row > header) sheet.Range(header, 1, row, columns.Count).SetAutoFilter();
                // Độ rộng theo nội dung (tối đa 500 dòng đầu cho nhanh), giới hạn 60 ký tự.
                sheet.Columns(1, columns.Count).AdjustToContents(header, Math.Min(row, header + 500));
                foreach (var column in sheet.Columns(1, columns.Count)) if (column.Width > 60) column.Width = 60;
            }
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void SetCell(IXLCell cell, string? value, CellKind kind)
    {
        if (string.IsNullOrEmpty(value)) return;
        switch (kind)
        {
            case CellKind.Number when decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number):
                cell.SetValue(number);
                cell.Style.NumberFormat.Format = number == decimal.Truncate(number) ? "#,##0" : "#,##0.##";
                return;
            case CellKind.Date when DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date):
                cell.SetValue(date);
                cell.Style.DateFormat.Format = "dd/MM/yyyy";
                return;
            case CellKind.DateTime when DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at):
                cell.SetValue(at);
                cell.Style.DateFormat.Format = "dd/MM/yyyy HH:mm";
                return;
            default:
                // SetValue(string) luôn lưu dạng chữ: "=cmd…" không thành công thức (chống chèn công thức).
                cell.SetValue(value);
                return;
        }
    }

    private static string SheetName(string title, HashSet<string> used)
    {
        var clean = new string((string.IsNullOrWhiteSpace(title) ? "Dữ liệu" : title).Where(ch => ch is not (':' or '\\' or '/' or '?' or '*' or '[' or ']')).ToArray())
            .Trim('\'').Trim();
        if (clean.Length == 0) clean = "Dữ liệu";
        if (clean.Length > 31) clean = clean[..31];
        var name = clean;
        for (var i = 2; !used.Add(name); i++) name = $"{(clean.Length > 27 ? clean[..27] : clean)} ({i})";
        return name;
    }

    // ---- pdf ----

    private byte[] Pdf(TabularDocument document)
    {
        EmsFontResolver.Ensure(fonts.Value);
        var pdf = new Document();
        pdf.Styles[StyleNames.Normal]!.Font.Name = EmsFontResolver.Family;
        pdf.Styles[StyleNames.Normal]!.Font.Size = 9;
        var section = pdf.AddSection();
        section.PageSetup = pdf.DefaultPageSetup.Clone();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.TopMargin = section.PageSetup.BottomMargin = Unit.FromCentimeter(1.5);
        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Alignment = ParagraphAlignment.Right;
        footer.Format.Font.Size = 8;
        footer.AddText("Trang ");
        footer.AddPageField();
        footer.AddText("/");
        footer.AddNumPagesField();

        var title = section.AddParagraph(document.Title);
        title.Format.Font.Size = 14;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromPoint(4);
        foreach (var note in document.Notes) section.AddParagraph(note).Format.Font.Size = 8;

        var width = Unit.FromCentimeter(29.7 - 3).Point;
        foreach (var part in document.Sections)
        {
            if (document.Sections.Count > 1)
            {
                var heading = section.AddParagraph(part.Title);
                heading.Format.Font.Bold = true;
                heading.Format.Font.Size = 11;
                heading.Format.SpaceBefore = Unit.FromPoint(10);
                heading.Format.SpaceAfter = Unit.FromPoint(4);
                heading.Format.KeepWithNext = true;
            }
            var columns = part.Table.Columns;
            if (columns.Count == 0)
            {
                section.AddParagraph("(Không có dữ liệu)");
                continue;
            }
            var fontSize = columns.Count <= 6 ? 9 : columns.Count <= 10 ? 8 : 7;
            var table = section.AddTable();
            table.Borders.Width = 0.5;
            table.Format.Font.Size = fontSize;
            foreach (var w in Widths(part, width)) table.AddColumn(Unit.FromPoint(w));
            var header = table.AddRow();
            header.HeadingFormat = true;
            header.Format.Font.Bold = true;
            header.Shading.Color = new Color(0xDC, 0xE6, 0xF1);
            for (var c = 0; c < columns.Count; c++) header.Cells[c].AddParagraph(columns[c]);
            var rows = part.Table.Rows.Take(fonts.Value.MaxRowsPerTable).ToList();
            foreach (var values in rows)
            {
                var row = table.AddRow();
                for (var c = 0; c < columns.Count && c < values.Count; c++)
                {
                    var kind = part.Kinds is { } kinds && c < kinds.Count ? kinds[c] : CellKind.Text;
                    var paragraph = row.Cells[c].AddParagraph(Display(values[c], kind));
                    if (kind == CellKind.Number) paragraph.Format.Alignment = ParagraphAlignment.Right;
                }
            }
            if (rows.Count == 0) table.AddRow().Cells[0].AddParagraph("(Không có dữ liệu)");
            if (part.Table.Rows.Count > rows.Count)
                section.AddParagraph($"… còn {part.Table.Rows.Count - rows.Count} dòng – xuất xlsx để xem đủ.").Format.Font.Italic = true;
        }

        var renderer = new PdfDocumentRenderer { Document = pdf };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>Chia bề ngang theo độ dài nội dung (tối thiểu 6%, tối đa 35% mỗi cột).</summary>
    private static IEnumerable<double> Widths(DocumentSection part, double total)
    {
        var columns = part.Table.Columns;
        var lengths = columns.Select((h, c) => Math.Max(h.Length, part.Table.Rows.Take(200).Select(r => c < r.Count ? r[c]?.Length ?? 0 : 0).DefaultIfEmpty(0).Max()))
            .Select(l => (double)Math.Clamp(l, 4, 60)).ToList();
        var sum = lengths.Sum();
        var shares = lengths.Select(l => Math.Clamp(l / sum, 0.06, 0.35)).ToList();
        var scale = 1 / shares.Sum();
        return shares.Select(s => s * scale * total);
    }

    private static string Display(string? value, CellKind kind)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return kind switch
        {
            CellKind.Number when decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) => n.ToString("#,##0.##", Vi),
            CellKind.Date when DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) => d.ToString("dd/MM/yyyy", Vi),
            CellKind.DateTime when DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) =>
                t.ToString("dd/MM/yyyy HH:mm", Vi),
            _ => value,
        };
    }

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
}

/// <summary>
/// Phông cho PDF (PDFsharp 6 bản Core không tự dùng phông hệ thống): một họ "EmsSans" ánh xạ tới tệp TTF có tiếng Việt – cấu hình Documents:Pdf hoặc
/// phông hệ thống phổ biến (DejaVu Sans / Liberation Sans trên Linux – ảnh Docker cài fonts-dejavu-core; Arial / Segoe UI trên Windows).
/// </summary>
internal sealed class EmsFontResolver(byte[] regular, byte[] bold) : IFontResolver
{
    public const string Family = "EmsSans";
    private static readonly object Gate = new();

    public static void Ensure(PdfFontOptions options)
    {
        if (GlobalFontSettings.FontResolver is EmsFontResolver) return;
        lock (Gate)
        {
            if (GlobalFontSettings.FontResolver is EmsFontResolver) return;
            var regularPath = Find(options.RegularFontPath, Regular)
                ?? throw new InvalidOperationException("Không tìm thấy phông TTF có tiếng Việt cho PDF – đặt Documents:Pdf:RegularFontPath.");
            var boldPath = Find(options.BoldFontPath, Bold) ?? regularPath;
            GlobalFontSettings.FontResolver = new EmsFontResolver(File.ReadAllBytes(regularPath), File.ReadAllBytes(boldPath));
        }
    }

    private static readonly string[] Regular =
    [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "/usr/share/fonts/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
        @"C:\Windows\Fonts\arial.ttf", @"C:\Windows\Fonts\segoeui.ttf",
    ];

    private static readonly string[] Bold =
    [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "/usr/share/fonts/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
        @"C:\Windows\Fonts\arialbd.ttf", @"C:\Windows\Fonts\segoeuib.ttf",
    ];

    private static string? Find(string? configured, string[] candidates) =>
        !string.IsNullOrWhiteSpace(configured) && File.Exists(configured) ? configured : candidates.FirstOrDefault(File.Exists);

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? "EmsSans-Bold" : "EmsSans-Regular", false, italic);

    public byte[]? GetFont(string faceName) => faceName == "EmsSans-Bold" ? bold : regular;
}

/// <summary>Đọc xlsx (trang tính đầu) cho nhập dữ liệu theo mẫu; dựng tệp mẫu xlsx.</summary>
public sealed class ClosedXmlSpreadsheetReader : ISpreadsheetReader
{
    public IReadOnlyList<(int Line, string[] Fields)> ReadFirstSheet(Stream content)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook(content);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException("Tệp không phải xlsx hợp lệ.", ex);
        }
        using (workbook)
        {
            var sheet = workbook.Worksheets.FirstOrDefault() ?? throw new InvalidDataException("Tệp xlsx không có trang tính.");
            var used = sheet.RangeUsed();
            if (used is null) return [];
            var lastColumn = used.LastColumn().ColumnNumber();
            var rows = new List<(int, string[])>();
            HashSet<int>? dateColumns = null;
            foreach (var row in sheet.RowsUsed())
            {
                // Dòng đầu = tiêu đề: cột ngày (tên chứa "Date" hoặc kết thúc "_At") đổi số seri Excel thành ngày (ô ngày nằm trong cột định dạng chữ).
                var fields = Enumerable.Range(1, lastColumn).Select(c => Text(row.Cell(c), dateColumns?.Contains(c) == true)).ToArray();
                dateColumns ??= Enumerable.Range(1, lastColumn).Where(c => IsDateHeader(fields[c - 1])).ToHashSet();
                if (fields.All(string.IsNullOrWhiteSpace)) continue;
                // Bỏ ô trống cuối dòng (như CSV không có dấu phẩy thừa).
                var count = fields.Length;
                while (count > 1 && string.IsNullOrEmpty(fields[count - 1])) count--;
                rows.Add((row.RowNumber(), fields[..count]));
            }
            return rows;
        }
    }

    /// <summary>Giá trị ô thành chuỗi như trong CSV: ngày → yyyy-MM-dd (có giờ → ISO 8601 giờ Việt Nam), số → dạng InvariantCulture.</summary>
    private static bool IsDateHeader(string header) =>
        header.Contains("Date", StringComparison.OrdinalIgnoreCase) || header.EndsWith("_At", StringComparison.OrdinalIgnoreCase);

    private static string Text(IXLCell cell, bool dateColumn)
    {
        var value = cell.Value;
        if (value.IsBlank) return "";
        if (dateColumn && value.IsNumber && value.GetNumber() is > 1 and < 2958465 and var serial)
            return Text(DateTime.FromOADate(serial));
        if (value.IsDateTime) return Text(value.GetDateTime());
        if (value.IsNumber) return value.GetNumber().ToString("0.############", CultureInfo.InvariantCulture);
        if (value.IsBoolean) return value.GetBoolean() ? "true" : "false";
        if (value.IsText) return value.GetText().Trim();
        return cell.GetFormattedString().Trim();
    }

    private static string Text(DateTime d) => d.TimeOfDay == TimeSpan.Zero
        ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : new DateTimeOffset(d, TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    public byte[] Template(string title, IReadOnlyList<(string Name, bool Required, string? Description)> columns)
    {
        using var workbook = new XLWorkbook();
        var data = workbook.Worksheets.Add("Dữ liệu");
        for (var c = 0; c < columns.Count; c++)
        {
            var cell = data.Cell(1, c + 1);
            cell.SetValue(columns[c].Name);
            cell.Style.Font.SetBold(columns[c].Required).Fill.SetBackgroundColor(XLColor.FromHtml(columns[c].Required ? "#FCE4D6" : "#DCE6F1"));
            if (!string.IsNullOrWhiteSpace(columns[c].Description))
                cell.CreateComment().AddText($"{(columns[c].Required ? "Bắt buộc. " : "")}{columns[c].Description}");
            // Cột ngày định dạng ngày; cột khác dạng chữ (giữ số 0 đầu mã, số điện thoại).
            data.Column(c + 1).Style.NumberFormat.Format = IsDateHeader(columns[c].Name) ? "yyyy-mm-dd" : "@";
        }
        data.SheetView.FreezeRows(1);
        data.Columns(1, Math.Max(1, columns.Count)).Width = 22;

        var guide = workbook.Worksheets.Add("Hướng dẫn");
        guide.Cell(1, 1).SetValue(title).Style.Font.SetBold().Font.SetFontSize(14);
        guide.Cell(2, 1).SetValue("Nhập dữ liệu từ dòng 2 của trang \"Dữ liệu\"; không đổi tên, không xóa dòng tiêu đề. Cột tô cam là bắt buộc. Ngày dạng yyyy-MM-dd.");
        guide.Cell(4, 1).SetValue("Cột");
        guide.Cell(4, 2).SetValue("Bắt buộc");
        guide.Cell(4, 3).SetValue("Mô tả");
        guide.Range(4, 1, 4, 3).Style.Font.SetBold();
        for (var c = 0; c < columns.Count; c++)
        {
            guide.Cell(5 + c, 1).SetValue(columns[c].Name);
            guide.Cell(5 + c, 2).SetValue(columns[c].Required ? "Có" : "Không");
            guide.Cell(5 + c, 3).SetValue(columns[c].Description ?? "");
        }
        guide.Column(1).Width = 26;
        guide.Column(2).Width = 10;
        guide.Column(3).Width = 90;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
