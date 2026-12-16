using Ems.SharedKernel.Results;

namespace Ems.SharedKernel.Domain;

/// <summary>
/// Số điện thoại Việt Nam (chủ dự án chốt 2026-12-10, chỉ áp cho số nhập mới hoặc sửa – số cũ trong CSDL giữ nguyên):
/// bỏ khoảng trắng, dấu chấm, gạch ngang, ngoặc; chấp nhận 0 + 9–10 chữ số (tổng 10–11 số) hoặc +84 + 9–10 chữ số. Giữ dạng đầu số người dùng nhập.
/// </summary>
public static class PhoneNumbers
{
    public static readonly Error Invalid = Error.Validation("phone",
        "Số điện thoại không hợp lệ: dùng dạng 0xxxxxxxxx hoặc +84xxxxxxxxx (10–11 chữ số).");

    /// <summary>Chuẩn hóa; null/rỗng → null; sai dạng → null kèm <paramref name="valid"/> = false.</summary>
    public static string? Normalize(string? value, out bool valid)
    {
        valid = true;
        if (string.IsNullOrWhiteSpace(value)) return null;
        var compact = new string(value.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-' or '(' or ')')).ToArray());
        string digits;
        if (compact.StartsWith("+84", StringComparison.Ordinal)) digits = compact[3..];
        else if (compact.StartsWith('0')) digits = compact[1..];
        else
        {
            valid = false;
            return null;
        }
        valid = digits.Length is 9 or 10 && digits.All(char.IsAsciiDigit);
        return valid ? compact : null;
    }

    /// <summary>Gán số mới: không đổi so với hiện tại (so theo chữ số) → giữ nguyên số cũ, kể cả số cũ sai dạng; đổi → phải đúng dạng.</summary>
    public static string? Assign(string? current, string? next)
    {
        if (Digits(current) == Digits(next)) return current;
        var normalized = Normalize(next, out var valid);
        Guard.Against(!valid, Invalid);
        return normalized;
    }

    private static string Digits(string? value) => new((value ?? "").Where(char.IsAsciiDigit).ToArray());
}
