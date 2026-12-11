using System.Globalization;
using ClosedXML.Excel;
using Ems.BuildingBlocks.Application.Exports;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace Ems.BuildingBlocks.Infrastructure.Documents;

/// <summary>
/// Thể thức và kỹ thuật trình bày văn bản hành chính – Nghị định 30/2020/NĐ-CP, Phụ lục I (quyết định chủ dự án 2026-11-28):
/// <list type="bullet">
/// <item>Phông Times New Roman (Linux: Liberation Serif cùng kích thước), khổ A4; lề trên 20 mm, dưới 20 mm, trái 30 mm, phải 15 mm.</item>
/// <item>Cơ quan chủ quản (in hoa, cỡ 12, đứng) / cơ quan ban hành (in hoa, cỡ 12, đậm, gạch dưới) bên trái; Quốc hiệu (in hoa, cỡ 12, đậm) – Tiêu ngữ
/// (cỡ 13, đậm, gạch dưới) bên phải; "Số: …/BC-…" cỡ 13 để văn thư ghi; địa danh, ngày tháng cỡ 13, nghiêng (ngày &lt; 10, tháng 1, 2 thêm số 0).</item>
/// <item>Tên loại văn bản in hoa cỡ 14 đậm, trích yếu cỡ 14 đậm, gạch dưới; nội dung cỡ 13, căn đều; bảng cỡ 10–11 có cột STT.</item>
/// <item>Nơi nhận ("Nơi nhận:" cỡ 12 đậm nghiêng, danh sách cỡ 11); khối ký người lập và thủ trưởng (in hoa cỡ 13 đậm); số trang giữa, phía trên, từ trang 2.</item>
/// </list>
/// Bảng nhiều cột (&gt; 7) → khổ ngang để đủ chỗ (lề giữ nguyên, lề trái 30 mm cho đóng quyển).
/// </summary>
public sealed partial class OfficeDocumentWriter
{
    private const string NationalName = "CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM";
    private const string Motto = "Độc lập - Tự do - Hạnh phúc";
    private const int WideColumns = 7;

    /// <summary>"Hà Nội, ngày 05 tháng 01 năm 2026" – ngày dưới 10 và tháng 1, 2 ghi thêm số 0 (NĐ 30/2020, Phụ lục I).</summary>
    internal static string PlaceAndDate(ReportHeader h) =>
        $"{h.Place}, ngày {h.Date.Day:00} tháng {(h.Date.Month <= 2 ? h.Date.Month.ToString("00", CultureInfo.InvariantCulture) : h.Date.Month.ToString(CultureInfo.InvariantCulture))} năm {h.Date.Year}";

    internal static string NumberLine(ReportHeader h) =>
        // Khoảng trống để ghi số khi đăng ký văn bản: khoảng trắng không ngắt (PDF gộp các khoảng trắng thường).
        $"Số:{new string(' ', 12)}/{h.TypeCode}{(string.IsNullOrWhiteSpace(h.OrganizationAbbreviation) ? "" : "-" + h.OrganizationAbbreviation.Trim())}";

    /// <summary>Trích yếu: tiêu đề bỏ phần "Báo cáo"/"Danh sách" đầu (đã là tên loại), viết hoa chữ đầu.</summary>
    internal static string Abstract(TabularDocument d, ReportHeader h)
    {
        var t = d.Title.Trim();
        foreach (var prefix in new[] { "Báo cáo ", "Danh sách " })
            if (t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) t = t[prefix.Length..];
        return t.Length == 0 ? t : char.ToUpper(t[0], CultureInfo.GetCultureInfo("vi-VN")) + t[1..];
    }

    // =====================================================================  PDF

    private byte[] AdministrativePdf(TabularDocument document, ReportHeader h)
    {
        EmsFontResolver.Ensure(fonts.Value);
        var pdf = new Document();
        var normal = pdf.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmsFontResolver.Serif;
        normal.Font.Size = 13;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(0);

        var wide = document.Sections.Any(s => s.Table.Columns.Count > WideColumns);
        var section = pdf.AddSection();
        var page = section.PageSetup;
        page.PageFormat = PageFormat.A4;
        page.Orientation = wide ? Orientation.Landscape : Orientation.Portrait;
        page.TopMargin = Unit.FromMillimeter(20);
        page.BottomMargin = Unit.FromMillimeter(20);
        page.LeftMargin = Unit.FromMillimeter(30);
        page.RightMargin = Unit.FromMillimeter(15);
        page.HeaderDistance = Unit.FromMillimeter(10);
        page.DifferentFirstPageHeaderFooter = true; // không đánh số trang 1
        var number = section.Headers.Primary.AddParagraph();
        number.Format.Alignment = ParagraphAlignment.Center;
        number.Format.Font.Size = 13;
        number.AddPageField();
        var width = (wide ? 297 : 210) - 30 - 15; // mm

        // Phần đầu: hai cột không viền.
        var top = section.AddTable();
        top.Borders.Visible = false;
        var leftWidth = wide ? 95.0 : 70.0;
        top.AddColumn(Unit.FromMillimeter(leftWidth));
        top.AddColumn(Unit.FromMillimeter(width - leftWidth));
        var r1 = top.AddRow();
        var left = r1.Cells[0];
        if (!string.IsNullOrWhiteSpace(h.ParentOrganization)) Line(left, h.ParentOrganization!.ToUpper(CultureInfo.GetCultureInfo("vi-VN")), 12);
        Line(left, h.Organization.ToUpper(CultureInfo.GetCultureInfo("vi-VN")), 12, bold: true);
        Rule(left, leftWidth, 28); // ~1/3–1/2 dòng tên cơ quan
        var right = r1.Cells[1];
        Line(right, NationalName, 12, bold: true);
        Line(right, Motto, 13, bold: true);
        Rule(right, width - leftWidth, 62); // bằng độ dài dòng tiêu ngữ
        var r2 = top.AddRow();
        r2.TopPadding = Unit.FromPoint(6);
        Line(r2.Cells[0], NumberLine(h), 13);
        Line(r2.Cells[1], PlaceAndDate(h), 13, italic: true);

        // Tên loại + trích yếu.
        var type = section.AddParagraph(h.DocumentType);
        type.Format.Alignment = ParagraphAlignment.Center;
        type.Format.Font.Size = 14;
        type.Format.Font.Bold = true;
        type.Format.SpaceBefore = Unit.FromPoint(18);
        var summary = section.AddParagraph(Abstract(document, h));
        summary.Format.Alignment = ParagraphAlignment.Center;
        summary.Format.Font.Size = 14;
        summary.Format.Font.Bold = true;
        var rule = section.AddParagraph();
        rule.Format.LeftIndent = Unit.FromMillimeter(width * 0.36);
        rule.Format.RightIndent = Unit.FromMillimeter(width * 0.36);
        rule.Format.Borders.Bottom.Width = Unit.FromPoint(0.75);
        rule.Format.SpaceAfter = Unit.FromPoint(12);

        // Căn cứ / kỳ báo cáo: đoạn văn căn đều, thụt dòng đầu 10 mm.
        foreach (var note in document.Notes)
        {
            var p = section.AddParagraph(note);
            p.Format.Alignment = ParagraphAlignment.Justify;
            p.Format.FirstLineIndent = Unit.FromMillimeter(10);
            p.Format.SpaceAfter = Unit.FromPoint(6);
        }

        // Nội dung: mỗi phần một mục có số thứ tự và một bảng có STT.
        var index = 0;
        foreach (var part in document.Sections)
        {
            index++;
            // Một phần duy nhất trùng trích yếu (danh sách) thì không lặp tiêu đề mục.
            if (document.Sections.Count > 1 || !part.Title.Equals(Abstract(document, h), StringComparison.OrdinalIgnoreCase))
            {
                var heading = section.AddParagraph(document.Sections.Count > 1 ? $"{index}. {part.Title}" : part.Title);
                heading.Format.Font.Bold = true;
                heading.Format.SpaceBefore = Unit.FromPoint(10);
                heading.Format.SpaceAfter = Unit.FromPoint(6);
                heading.Format.KeepWithNext = true;
            }
            AddDataTable(section, part, width);
        }

        AddSignatureBlock(section, h, width);

        var renderer = new PdfDocumentRenderer { Document = pdf };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static void Line(Cell cell, string text, double size, bool bold = false, bool italic = false)
    {
        var p = cell.AddParagraph(text);
        p.Format.Alignment = ParagraphAlignment.Center;
        p.Format.Font.Size = size;
        p.Format.Font.Bold = bold;
        p.Format.Font.Italic = italic;
    }

    /// <summary>Đường kẻ ngang liền, căn giữa dưới tên cơ quan / tiêu ngữ, dài <paramref name="lengthMm"/> mm.</summary>
    private static void Rule(Cell cell, double cellWidthMm, double lengthMm)
    {
        var p = cell.AddParagraph();
        var indent = Math.Max(0, (cellWidthMm - lengthMm) / 2);
        p.Format.LeftIndent = Unit.FromMillimeter(indent);
        p.Format.RightIndent = Unit.FromMillimeter(indent);
        p.Format.Borders.Bottom.Width = Unit.FromPoint(0.75);
        p.Format.Font.Size = 2;
    }

    private void AddDataTable(Section section, DocumentSection part, double widthMm)
    {
        var columns = part.Table.Columns;
        if (columns.Count == 0)
        {
            section.AddParagraph("(Không có số liệu)").Format.Font.Italic = true;
            return;
        }
        var size = columns.Count <= 5 ? 12 : columns.Count <= WideColumns ? 11 : columns.Count <= 20 ? 10 : 8; // > 20 cột: bảng lưới theo ngày
        var table = section.AddTable();
        table.Borders.Width = Unit.FromPoint(0.5);
        table.Format.Font.Size = size;
        table.TopPadding = table.BottomPadding = Unit.FromPoint(2);
        table.Rows.LeftIndent = 0;
        const double stt = 11; // mm
        table.AddColumn(Unit.FromMillimeter(stt));
        foreach (var w in Widths(part, Unit.FromMillimeter(widthMm - stt).Point)) table.AddColumn(Unit.FromPoint(w));
        var header = table.AddRow();
        header.HeadingFormat = true; // lặp tiêu đề bảng mỗi trang
        header.Format.Font.Bold = true;
        header.Format.Alignment = ParagraphAlignment.Center;
        header.VerticalAlignment = VerticalAlignment.Center;
        header.Shading.Color = new Color(0xF2, 0xF2, 0xF2);
        header.Cells[0].AddParagraph("STT");
        for (var c = 0; c < columns.Count; c++) header.Cells[c + 1].AddParagraph(columns[c]);
        var rows = part.Table.Rows.Take(fonts.Value.MaxRowsPerTable).ToList();
        var n = 0;
        foreach (var values in rows)
        {
            var row = table.AddRow();
            row.VerticalAlignment = VerticalAlignment.Center;
            row.Cells[0].AddParagraph((++n).ToString(CultureInfo.InvariantCulture)).Format.Alignment = ParagraphAlignment.Center;
            for (var c = 0; c < columns.Count && c < values.Count; c++)
            {
                var kind = part.Kinds is { } kinds && c < kinds.Count ? kinds[c] : CellKind.Text;
                var p = row.Cells[c + 1].AddParagraph(Display(values[c], kind));
                p.Format.Alignment = kind == CellKind.Number ? ParagraphAlignment.Right
                    : kind is CellKind.Date or CellKind.DateTime ? ParagraphAlignment.Center : ParagraphAlignment.Left;
            }
        }
        if (rows.Count == 0)
        {
            var empty = table.AddRow();
            empty.Cells[0].MergeRight = columns.Count;
            var p = empty.Cells[0].AddParagraph("(Không có số liệu)");
            p.Format.Alignment = ParagraphAlignment.Center;
            p.Format.Font.Italic = true;
        }
        if (part.Table.Rows.Count > rows.Count)
            section.AddParagraph($"(Còn {part.Table.Rows.Count - rows.Count} dòng – xem đủ trong tệp Excel.)").Format.Font.Italic = true;
    }

    /// <summary>Nơi nhận (trái) – người lập (giữa) – thủ trưởng (phải), không viền; giữ liền một khối.</summary>
    private static void AddSignatureBlock(Section section, ReportHeader h, double widthMm)
    {
        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(12);
        var table = section.AddTable();
        table.Borders.Visible = false;
        table.KeepTogether = true;
        var w1 = widthMm * 0.34;
        var w2 = widthMm * 0.30;
        table.AddColumn(Unit.FromMillimeter(w1));
        table.AddColumn(Unit.FromMillimeter(w2));
        table.AddColumn(Unit.FromMillimeter(widthMm - w1 - w2));
        var row = table.AddRow();
        row.KeepWith = 0;

        var recipients = row.Cells[0];
        var title = recipients.AddParagraph("Nơi nhận:");
        title.Format.Font.Size = 12;
        title.Format.Font.Bold = true;
        title.Format.Font.Italic = true;
        for (var i = 0; i < h.Recipients.Count; i++)
            recipients.AddParagraph($"- {h.Recipients[i]}{(i == h.Recipients.Count - 1 ? "." : ";")}").Format.Font.Size = 11;

        var preparer = row.Cells[1];
        Line(preparer, "NGƯỜI LẬP BIỂU", 13, bold: true);
        Line(preparer, "(Ký, ghi rõ họ tên)", 12, italic: true);
        SignSpace(preparer);
        if (!string.IsNullOrWhiteSpace(h.PreparerName)) Line(preparer, h.PreparerName!, 13, bold: true);

        var head = row.Cells[2];
        if (!string.IsNullOrWhiteSpace(h.SignerAuthority)) Line(head, h.SignerAuthority!.ToUpper(CultureInfo.GetCultureInfo("vi-VN")), 13, bold: true);
        Line(head, h.SignerTitle.ToUpper(CultureInfo.GetCultureInfo("vi-VN")), 13, bold: true);
        Line(head, "(Ký, ghi rõ họ tên, đóng dấu)", 12, italic: true);
        SignSpace(head);
    }

    private static void SignSpace(Cell cell) => cell.AddParagraph().Format.SpaceBefore = Unit.FromMillimeter(22);

    // =====================================================================  XLSX

    /// <summary>
    /// xlsx in được theo cùng thể thức: phần đầu, tên loại + trích yếu, bảng có STT (tiêu đề lặp khi in), khối ký ở trang tính cuối; khổ A4, lề NĐ 30,
    /// vừa chiều ngang một trang; phông Times New Roman.
    /// </summary>
    private static byte[] AdministrativeXlsx(TabularDocument document, ReportHeader h)
    {
        using var workbook = new XLWorkbook();
        workbook.Style.Font.FontName = "Times New Roman";
        workbook.Style.Font.FontSize = 12;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sections = document.Sections.Count > 0 ? document.Sections : [new DocumentSection(document.Title, new ExportTable([], []))];
        for (var s = 0; s < sections.Count; s++)
        {
            var part = sections[s];
            var sheet = workbook.Worksheets.Add(SheetName(part.Title, names));
            var columns = part.Table.Columns;
            var last = Math.Max(columns.Count + 1, 4); // + STT; tối thiểu 4 cột để chia phần đầu
            var split = Math.Max(2, last * 2 / 5);

            // Phần đầu.
            var row = 1;
            if (!string.IsNullOrWhiteSpace(h.ParentOrganization)) Merge(sheet, row, 1, split, h.ParentOrganization!.ToUpper(CultureInfo.GetCultureInfo("vi-VN")), 12);
            Merge(sheet, row, split + 1, last, NationalName, 12, bold: true);
            row++;
            Merge(sheet, row, 1, split, h.Organization.ToUpper(CultureInfo.GetCultureInfo("vi-VN")), 12, bold: true, underline: true);
            Merge(sheet, row, split + 1, last, Motto, 13, bold: true, underline: true);
            row += 2;
            Merge(sheet, row, 1, split, NumberLine(h), 12);
            Merge(sheet, row, split + 1, last, PlaceAndDate(h), 12, italic: true);
            row += 2;
            Merge(sheet, row++, 1, last, h.DocumentType, 14, bold: true);
            Merge(sheet, row++, 1, last, sections.Count > 1 ? $"{Abstract(document, h)} – {part.Title}" : Abstract(document, h), 14, bold: true);
            row++;
            foreach (var note in document.Notes)
            {
                var c = sheet.Range(row, 1, row, last).Merge();
                c.Value = note;
                c.Style.Alignment.WrapText = true;
                c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                row++;
            }
            row++;

            // Bảng.
            var header = row;
            sheet.Cell(header, 1).SetValue("STT");
            for (var c = 0; c < columns.Count; c++) sheet.Cell(header, c + 2).SetValue(columns[c]);
            var headerRange = sheet.Range(header, 1, header, columns.Count + 1);
            headerRange.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#F2F2F2"));
            headerRange.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center)
                .Alignment.SetWrapText();
            var n = 0;
            foreach (var values in part.Table.Rows)
            {
                row++;
                sheet.Cell(row, 1).SetValue(++n).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                for (var c = 0; c < columns.Count && c < values.Count; c++)
                    SetCell(sheet.Cell(row, c + 2), values[c], part.Kinds is { } kinds && c < kinds.Count ? kinds[c] : CellKind.Text);
            }
            var table = sheet.Range(header, 1, Math.Max(row, header), columns.Count + 1);
            table.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorder(XLBorderStyleValues.Thin);
            table.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            if (row > header) sheet.Range(header, 1, row, columns.Count + 1).SetAutoFilter();
            sheet.Column(1).Width = 6;
            if (columns.Count > 0)
            {
                sheet.Columns(2, columns.Count + 1).AdjustToContents(header, Math.Min(row, header + 500));
                foreach (var column in sheet.Columns(2, columns.Count + 1)) column.Width = Math.Clamp(column.Width, 8, 50);
            }
            sheet.SheetView.FreezeRows(header);

            // Khối ký ở trang tính cuối.
            if (s == sections.Count - 1)
            {
                row += 2;
                var third = Math.Max(1, last / 3);
                sheet.Cell(row, 1).SetValue("Nơi nhận:").Style.Font.SetBold().Font.SetItalic();
                Merge(sheet, row, third + 1, 2 * third, "NGƯỜI LẬP BIỂU", 12, bold: true);
                var headTitle = string.IsNullOrWhiteSpace(h.SignerAuthority) ? h.SignerTitle : $"{h.SignerAuthority}\n{h.SignerTitle}";
                Merge(sheet, row, 2 * third + 1, last, headTitle.ToUpper(CultureInfo.GetCultureInfo("vi-VN")), 12, bold: true);
                if (headTitle.Contains('\n')) sheet.Row(row).Height = 32;
                for (var i = 0; i < h.Recipients.Count; i++)
                    sheet.Cell(row + 1 + i, 1).SetValue($"- {h.Recipients[i]}{(i == h.Recipients.Count - 1 ? "." : ";")}").Style.Font.SetFontSize(11);
                Merge(sheet, row + 1, third + 1, 2 * third, "(Ký, ghi rõ họ tên)", 11, italic: true);
                Merge(sheet, row + 1, 2 * third + 1, last, "(Ký, ghi rõ họ tên, đóng dấu)", 11, italic: true);
                if (!string.IsNullOrWhiteSpace(h.PreparerName)) Merge(sheet, row + 6, third + 1, 2 * third, h.PreparerName!, 12, bold: true);
                row += 6;
            }

            // In ấn: A4, lề NĐ 30 (inch), vừa ngang một trang, lặp hàng tiêu đề bảng.
            var setup = sheet.PageSetup;
            setup.PaperSize = XLPaperSize.A4Paper;
            setup.PageOrientation = columns.Count > WideColumns ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
            setup.Margins.Top = 20 / 25.4;
            setup.Margins.Bottom = 20 / 25.4;
            setup.Margins.Left = 30 / 25.4;
            setup.Margins.Right = 15 / 25.4;
            setup.Margins.Header = 10 / 25.4;
            setup.Margins.Footer = 10 / 25.4;
            setup.FitToPages(1, 0);
            setup.CenterHorizontally = true;
            setup.SetRowsToRepeatAtTop(header, header);
            setup.Header.Center.AddText("&P", XLHFOccurrence.EvenPages);
            setup.Header.Center.AddText("&P", XLHFOccurrence.OddPages);
            setup.DifferentFirstPageOnHF = true;
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Merge(IXLWorksheet sheet, int row, int from, int to, string text, double size, bool bold = false, bool italic = false,
        bool underline = false)
    {
        var range = sheet.Range(row, from, row, Math.Max(from, to)).Merge();
        range.Value = text;
        range.Style.Font.FontSize = size;
        range.Style.Font.Bold = bold;
        range.Style.Font.Italic = italic;
        if (underline) range.Style.Font.Underline = XLFontUnderlineValues.Single;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.WrapText = true;
    }
}
