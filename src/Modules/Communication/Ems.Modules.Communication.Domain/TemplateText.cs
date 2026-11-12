using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Ems.Modules.Communication.Domain;

/// <summary>
/// Biến cá nhân hóa dạng <c>{{Ten_Bien}}</c> (FR-EML-003). Giá trị điền vào nội dung HTML được mã hóa HTML
/// để dữ liệu người nhận không chèn được thẻ vào thư.
/// </summary>
public static partial class TemplateText
{
    /// <summary>Biến có sẵn lấy từ hồ sơ nhân viên lúc chốt người nhận (SQ07 "Chốt dữ liệu từng người").</summary>
    /// <summary>Chỉ mã hóa ký tự có nghĩa trong HTML (&lt; &gt; &amp; dấu nháy…), giữ nguyên chữ tiếng Việt.</summary>
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    public static readonly IReadOnlyList<string> BuiltInVariables = ["Employee_Code", "Employee_Name", "Email", "Department_Name", "Contact_Name", "Customer_Name"];

    [GeneratedRegex(@"\{\{\s*([A-Za-z][A-Za-z0-9_]{0,59})\s*\}\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]{0,59}$")]
    private static partial Regex Name();

    public static bool IsValidName(string name) => Name().IsMatch(name);

    /// <summary>Tên biến dùng trong văn bản (không trùng, giữ thứ tự xuất hiện).</summary>
    public static IReadOnlyList<string> VariablesIn(params string[] texts) =>
        texts.SelectMany(t => Placeholder().Matches(t ?? string.Empty).Select(m => m.Groups[1].Value))
            .Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Điền biến; biến không có giá trị (hoặc rỗng) được trả về trong <c>Missing</c> và giữ nguyên chỗ đặt.</summary>
    public static (string Text, IReadOnlyList<string> Missing) Render(string text, IReadOnlyDictionary<string, string?> values, bool html)
    {
        var missing = new List<string>();
        var result = Placeholder().Replace(text, m =>
        {
            var name = m.Groups[1].Value;
            if (values.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value))
                return html ? Html.Encode(value) : value;
            if (!missing.Contains(name)) missing.Add(name);
            return m.Value;
        });
        return (result, missing);
    }

    /// <summary>Đánh dấu bản gửi thử (FR-EML-006).</summary>
    public static string TestSubject(string subject) => new StringBuilder("[GỬI THỬ] ").Append(subject).ToString();
}
