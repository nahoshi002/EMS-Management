#:project ../src/BuildingBlocks/Ems.BuildingBlocks.Infrastructure/Ems.BuildingBlocks.Infrastructure.csproj
// Chuyển một chương hướng dẫn Markdown (docs/guides/*.md) sang Word .docx để bàn giao (quyết định 2026-11-28: hướng dẫn cài đặt "Markdown + Word").
// Bản Markdown là gốc; sửa Markdown rồi chạy lại:
//   dotnet run tools/guide-docx.cs -- EMS-Management/EMS_repo_starter/docs/guides/22-cai-dat-he-thong.md
// Trình bày: A4, Times New Roman 13, lề trên 20 – dưới 20 – trái 30 – phải 15 mm, số trang giữa phía trên (NĐ 30/2020); mã lệnh Consolas 9,5.
// Dùng DocumentFormat.OpenXml có sẵn (kéo theo ClosedXML) – không thêm gói. Hỗ trợ phần Markdown các chương hướng dẫn dùng: tiêu đề, đoạn, trích dẫn,
// danh sách (gạch đầu dòng / số, lồng nhau), bảng, khối mã (mermaid in dạng mã kèm ghi chú), **đậm**, `mã`, [liên kết](…) → chữ.
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

if (args.Length < 1) { Console.Error.WriteLine("Cách dùng: dotnet run tools/guide-docx.cs -- <tệp.md> [tệp.docx]"); return 1; }
var input = args[0];
var output = args.Length > 1 ? args[1] : Path.ChangeExtension(input, ".docx");
var lines = File.ReadAllLines(input);

const string Serif = "Times New Roman", Mono = "Consolas";
const int UsableDxa = 9354; // (210 − 30 − 15) mm

using var doc = WordprocessingDocument.Create(output, WordprocessingDocumentType.Document);
var main = doc.AddMainDocumentPart();
main.Document = new Document(new Body());
var body = main.Document.Body!;
AddStyles(main);

// Số trang giữa phía trên, không đánh ở trang 1.
var headerPart = main.AddNewPart<HeaderPart>();
headerPart.Header = new Header(new Paragraph(new ParagraphProperties(new Justification { Val = JustificationValues.Center }),
    new Run(new RunProperties(new RunFonts { Ascii = Serif, HighAnsi = Serif }, new FontSize { Val = "26" }),
        new FieldChar { FieldCharType = FieldCharValues.Begin }), new Run(new FieldCode(" PAGE ") { Space = SpaceProcessingModeValues.Preserve }),
    new Run(new FieldChar { FieldCharType = FieldCharValues.End })));
var firstHeader = main.AddNewPart<HeaderPart>();
firstHeader.Header = new Header(new Paragraph());

for (var i = 0; i < lines.Length; i++)
{
    var line = lines[i];
    if (string.IsNullOrWhiteSpace(line) || line.Trim() == "---") continue;

    if (line.TrimStart().StartsWith("```"))
    {
        var indent = line.Length - line.TrimStart().Length;
        var lang = line.Trim()[3..].Trim();
        var code = new List<string>();
        for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith("```"); i++)
            code.Add(lines[i].Length >= indent && string.IsNullOrWhiteSpace(lines[i][..indent]) ? lines[i][indent..] : lines[i].TrimStart());
        if (lang == "mermaid") body.Append(Para("(Sơ đồ dạng Mermaid – xem hình trong bản Markdown trên GitHub hoặc mermaid.live.)", italic: true, size: 22));
        foreach (var c in code) body.Append(CodeLine(c));
        body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { After = "60", Before = "0" })));
        continue;
    }

    var heading = Regex.Match(line, @"^(#{1,4})\s+(.*)$");
    if (heading.Success)
    {
        var level = heading.Groups[1].Value.Length;
        body.Append(Para(heading.Groups[2].Value, style: level == 1 ? "Title" : $"Heading{level - 1}"));
        continue;
    }

    if (line.StartsWith('>'))
    {
        var quote = new List<string>();
        for (; i < lines.Length && lines[i].StartsWith('>'); i++) quote.Add(lines[i].TrimStart('>').Trim());
        i--;
        body.Append(Para(string.Join(" ", quote), italic: true, indentDxa: 400));
        continue;
    }

    if (line.TrimStart().StartsWith('|'))
    {
        var rows = new List<string[]>();
        for (; i < lines.Length && lines[i].TrimStart().StartsWith('|'); i++)
        {
            var cells = SplitRow(lines[i]);
            if (cells.All(c => Regex.IsMatch(c, @"^:?-{2,}:?$"))) continue;
            rows.Add(cells);
        }
        i--;
        body.Append(Table(rows));
        body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { After = "0", Before = "0" })));
        continue;
    }

    var item = Regex.Match(line, @"^(\s*)([-*]|\d+\.)\s+(.*)$");
    if (item.Success)
    {
        var depth = item.Groups[1].Value.Length / 2;
        var text = item.Groups[3].Value;
        // Dòng tiếp nối của cùng mục (thụt lề, không phải mục mới, không phải khối mã).
        while (i + 1 < lines.Length && lines[i + 1].StartsWith("  ") && !Regex.IsMatch(lines[i + 1], @"^\s*([-*]|\d+\.)\s+") && !lines[i + 1].TrimStart().StartsWith("```")
               && !string.IsNullOrWhiteSpace(lines[i + 1]))
            text += " " + lines[++i].Trim();
        var marker = item.Groups[2].Value is "-" or "*" ? "–" : item.Groups[2].Value;
        body.Append(ListItem(marker, text, depth));
        continue;
    }

    // Đoạn văn: gộp các dòng liền nhau.
    var paragraph = line.Trim();
    while (i + 1 < lines.Length && !string.IsNullOrWhiteSpace(lines[i + 1]) && !Regex.IsMatch(lines[i + 1], @"^(#|>|\||```|\s*([-*]|\d+\.)\s|---)"))
        paragraph += " " + lines[++i].Trim();
    if (Regex.IsMatch(paragraph, @"^!\[.*\]\(.*\)$")) continue; // ảnh
    body.Append(Para(paragraph, justify: !paragraph.Contains('`'))); // đoạn có mã dài: căn trái để không giãn chữ
}

body.Append(new SectionProperties(
    new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(headerPart) },
    new HeaderReference { Type = HeaderFooterValues.First, Id = main.GetIdOfPart(firstHeader) },
    new PageSize { Width = 11906, Height = 16838 },
    new PageMargin { Top = 1134, Bottom = 1134, Left = 1701, Right = 851, Header = 567, Footer = 567, Gutter = 0 },
    new TitlePage()));
main.Document.Save();
Console.WriteLine($"Đã ghi {output}");
return 0;

static string[] SplitRow(string row)
{
    var t = row.Trim();
    if (t.StartsWith('|')) t = t[1..];
    if (t.EndsWith('|')) t = t[..^1];
    // Không tách tại "\|" và tại "|" nằm trong `mã`.
    var cells = new List<string>();
    var current = new System.Text.StringBuilder();
    var inCode = false;
    for (var k = 0; k < t.Length; k++)
    {
        var ch = t[k];
        if (ch == '\\' && k + 1 < t.Length && t[k + 1] == '|') { current.Append('|'); k++; continue; }
        if (ch == '`') inCode = !inCode;
        if (ch == '|' && !inCode) { cells.Add(current.ToString().Trim()); current.Clear(); continue; }
        current.Append(ch);
    }
    cells.Add(current.ToString().Trim());
    return cells.ToArray();
}

static IEnumerable<Run> Inline(string text, bool bold = false, bool italic = false, int? size = null)
{
    text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]*\)", "");
    text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
    text = text.Replace("<br>", " ").Replace("&lt;", "<").Replace("&gt;", ">");
    foreach (Match m in Regex.Matches(text, @"(`[^`]+`|\*\*[^*]+\*\*|[^`*]+|\*)"))
    {
        var v = m.Value;
        if (v.StartsWith('`')) yield return MakeRun(v.Trim('`'), bold, italic, size is null ? 22 : size - 2, Mono);
        else if (v.StartsWith("**") && v.Length > 4) yield return MakeRun(v[2..^2].Replace("`", ""), true, italic, size);
        else yield return MakeRun(v, bold, italic, size);
    }
}

static Run MakeRun(string text, bool bold, bool italic, int? size, string font = Serif)
{
    var props = new RunProperties(new RunFonts { Ascii = font, HighAnsi = font, ComplexScript = font });
    if (bold) props.Append(new Bold());
    if (italic) props.Append(new Italic());
    if (size is { } s) props.Append(new FontSize { Val = s.ToString() });
    return new Run(props, new Text(text) { Space = SpaceProcessingModeValues.Preserve });
}

static Paragraph Para(string text, string? style = null, bool italic = false, bool justify = false, int indentDxa = 0, int? size = null)
{
    var pp = new ParagraphProperties();
    if (style is not null) pp.Append(new ParagraphStyleId { Val = style });
    if (indentDxa > 0) pp.Append(new Indentation { Left = indentDxa.ToString() });
    if (justify) pp.Append(new Justification { Val = JustificationValues.Both });
    var p = new Paragraph(pp);
    p.Append(Inline(text, italic: italic, size: size));
    return p;
}

static Paragraph ListItem(string marker, string text, int depth)
{
    var left = 360 + depth * 360;
    var p = new Paragraph(new ParagraphProperties(new Indentation { Left = left.ToString(), Hanging = "360" },
        new SpacingBetweenLines { After = "60" }, new Justification { Val = JustificationValues.Both }));
    p.Append(MakeRun(marker + "\t", false, false, null));
    p.Append(Inline(text));
    return p;
}

static Paragraph CodeLine(string text) =>
    new(new ParagraphProperties(new SpacingBetweenLines { After = "0", Before = "0", Line = "240", LineRule = LineSpacingRuleValues.Auto },
            new Shading { Val = ShadingPatternValues.Clear, Fill = "F2F2F2", Color = "auto" }, new Indentation { Left = "113" }, new KeepLines()),
        MakeRun(text.Length == 0 ? " " : text, false, false, 19, Mono));

static Table Table(List<string[]> rows)
{
    var columns = rows.Max(r => r.Length);
    // Mỗi cột tối thiểu đủ một từ dài nhất (không ngắt giữa từ), phần còn lại chia theo độ dài nội dung.
    var lengths = Enumerable.Range(0, columns).Select(c => (double)Math.Clamp(rows.Max(r => c < r.Length ? r[c].Length : 0), 6, 70)).ToList();
    var minimum = Enumerable.Range(0, columns).Select(c => Math.Min(rows.Max(r => c < r.Length ? r[c].Replace("`", "").Replace("**", "").Split(' ', '/').Max(w => w.Length) : 0), 16) * 115 + 220).ToList();
    var spare = Math.Max(0, UsableDxa - minimum.Sum());
    var widths = Enumerable.Range(0, columns).Select(c => minimum[c] + (int)(lengths[c] / lengths.Sum() * spare)).ToList();
    if (widths.Sum() > UsableDxa) widths = widths.Select(w => w * UsableDxa / widths.Sum()).ToList();
    widths[^1] += UsableDxa - widths.Sum();
    var border = new TableBorders(
        new TopBorder { Val = BorderValues.Single, Size = 4 }, new BottomBorder { Val = BorderValues.Single, Size = 4 },
        new LeftBorder { Val = BorderValues.Single, Size = 4 }, new RightBorder { Val = BorderValues.Single, Size = 4 },
        new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4 }, new InsideVerticalBorder { Val = BorderValues.Single, Size = 4 });
    var table = new Table(new TableProperties(new TableWidth { Width = UsableDxa.ToString(), Type = TableWidthUnitValues.Dxa }, border,
        new TableLayout { Type = TableLayoutValues.Fixed },
        new TableCellMarginDefault(new TopMargin { Width = "40", Type = TableWidthUnitValues.Dxa }, new BottomMargin { Width = "40", Type = TableWidthUnitValues.Dxa },
            new TableCellLeftMargin { Width = 80, Type = TableWidthValues.Dxa }, new TableCellRightMargin { Width = 80, Type = TableWidthValues.Dxa })));
    table.Append(new TableGrid(widths.Select(w => new GridColumn { Width = w.ToString() })));
    for (var r = 0; r < rows.Count; r++)
    {
        var header = r == 0;
        var tr = new TableRow();
        if (header) tr.Append(new TableRowProperties(new TableHeader(), new CantSplit()));
        for (var c = 0; c < columns; c++)
        {
            var cp = new TableCellProperties(new TableCellWidth { Width = widths[c].ToString(), Type = TableWidthUnitValues.Dxa });
            if (header) cp.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = "E7E6E6", Color = "auto" });
            // Dòng tiêu đề không đứng một mình cuối trang.
            var p = new Paragraph(new ParagraphProperties(new SpacingBetweenLines { After = "0", Before = "0" }, header ? new KeepNext() : null!,
                new Justification { Val = header ? JustificationValues.Center : JustificationValues.Left }));
            p.Append(Inline(c < rows[r].Length ? rows[r][c] : "", bold: header, size: 22));
            tr.Append(new TableCell(cp, p));
        }
        table.Append(tr);
    }
    return table;
}

static void AddStyles(MainDocumentPart main)
{
    var part = main.AddNewPart<StyleDefinitionsPart>();
    RunProperties Font(int size, bool bold = false)
    {
        var rp = new RunProperties(new RunFonts { Ascii = Serif, HighAnsi = Serif, ComplexScript = Serif, EastAsia = Serif }, new FontSize { Val = size.ToString() },
            new FontSizeComplexScript { Val = size.ToString() });
        if (bold) rp.Append(new Bold());
        return rp;
    }
    Style Heading(string id, string name, int size, int before, int after, int outline, bool center = false)
    {
        var pp = new StyleParagraphProperties(new KeepNext(), new SpacingBetweenLines { Before = before.ToString(), After = after.ToString() },
            new OutlineLevel { Val = outline });
        if (center) pp.Append(new Justification { Val = JustificationValues.Center });
        return new Style(new StyleName { Val = name }, new BasedOn { Val = "Normal" }, new NextParagraphStyle { Val = "Normal" }, new PrimaryStyle(), pp,
            new StyleRunProperties(Font(size, true).ChildElements.Select(e => e.CloneNode(true)))) { Type = StyleValues.Paragraph, StyleId = id };
    }
    part.Styles = new Styles(
        new DocDefaults(
            new RunPropertiesDefault(new RunPropertiesBaseStyle(new RunFonts { Ascii = Serif, HighAnsi = Serif, ComplexScript = Serif, EastAsia = Serif },
                new FontSize { Val = "26" }, new FontSizeComplexScript { Val = "26" }, new Languages { Val = "vi-VN" })),
            new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(new SpacingBetweenLines { After = "120", Line = "276", LineRule = LineSpacingRuleValues.Auto }))),
        new Style(new StyleName { Val = "Normal" }, new PrimaryStyle()) { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true },
        Heading("Title", "Title", 32, 0, 240, 0, center: true),
        Heading("Heading1", "heading 1", 28, 360, 120, 0),
        Heading("Heading2", "heading 2", 26, 240, 120, 1),
        Heading("Heading3", "heading 3", 26, 200, 80, 2));
}
