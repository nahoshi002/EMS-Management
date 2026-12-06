using System.Globalization;
using System.Text;

namespace Ems.SharedKernel.Banking;

// Danh mục ngân hàng trả lương (bước 7 – chủ dự án chốt 2026-12-06) – dùng chung cho miền HR/PAY và hạ tầng kết nối ngân hàng.

/// <summary>Một ngân hàng trong danh mục EMS: mã nội bộ, tên, mã BIN NAPAS (dùng chung cho chuyển khoản liên ngân hàng/VietQR).</summary>
public sealed record BankInfo(string Code, string Name, string ShortName, string Bin);

/// <summary>Danh mục 4 ngân hàng bệnh viện dùng trả lương (chốt 2026-12-06).</summary>
public static class BankCatalog
{
    public static readonly IReadOnlyList<BankInfo> All =
    [
        new("VBA", "Ngân hàng Nông nghiệp và Phát triển Nông thôn Việt Nam", "Agribank", "970405"),
        new("CTG", "Ngân hàng TMCP Công Thương Việt Nam", "VietinBank", "970415"),
        new("BIDV", "Ngân hàng TMCP Đầu tư và Phát triển Việt Nam", "BIDV", "970418"),
        new("VCB", "Ngân hàng TMCP Ngoại thương Việt Nam", "Vietcombank", "970436"),
    ];

    public static BankInfo? Find(string? code) => All.FirstOrDefault(b => b.Code.Equals(code?.Trim(), StringComparison.OrdinalIgnoreCase));
}

public static class BankText
{
    /// <summary>In hoa, bỏ dấu tiếng Việt (Đ → D), gộp khoảng trắng – cách ngân hàng ghi tên chủ tài khoản.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var text = value.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return string.Join(' ', builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Che số tài khoản: chỉ giữ 4 số cuối.</summary>
    public static string Mask(string? number) => string.IsNullOrEmpty(number) ? "" : number.Length <= 4 ? "••••" : "••••" + number[^4..];
}
