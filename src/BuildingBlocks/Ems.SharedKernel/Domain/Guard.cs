using Ems.SharedKernel.Results;

namespace Ems.SharedKernel.Domain;

/// <summary>Kiểm tra đầu vào trong entity; vi phạm ném <see cref="DomainException"/> loại Validation (400).</summary>
public static class Guard
{
    /// <summary>Chuỗi bắt buộc: cắt khoảng trắng, không rỗng, không vượt độ dài cột.</summary>
    public static string Required(string? value, string field, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) throw Invalid(field, Texts.F("Trường {0} là bắt buộc.", field));
        if (trimmed.Length > maxLength) throw Invalid(field, Texts.F("Trường {0} tối đa {1} ký tự.", field, maxLength));
        return trimmed;
    }

    /// <summary>Chuỗi không bắt buộc: chuỗi rỗng thành null.</summary>
    public static string? Optional(string? value, string field, int maxLength = int.MaxValue)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        if (trimmed.Length > maxLength) throw Invalid(field, Texts.F("Trường {0} tối đa {1} ký tự.", field, maxLength));
        return trimmed;
    }

    public static Guid Required(Guid value, string field) =>
        value == Guid.Empty ? throw Invalid(field, Texts.F("Trường {0} là bắt buộc.", field)) : value;

    public static int NonNegative(int value, string field) =>
        value < 0 ? throw Invalid(field, Texts.F("Trường {0} không được âm.", field)) : value;

    /// <summary>Ném lỗi đã cho nếu điều kiện đúng.</summary>
    public static void Against(bool condition, Error error)
    {
        if (condition) throw new DomainException(error);
    }

    private static DomainException Invalid(string field, string message) => new(Error.Validation(field, message));
}
