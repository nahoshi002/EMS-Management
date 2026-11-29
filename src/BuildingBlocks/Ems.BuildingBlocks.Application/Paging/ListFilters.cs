using System.Globalization;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;

namespace Ems.BuildingBlocks.Application.Paging;

// Lọc theo cột cho mọi danh sách (chốt 2026-11-28, ADR-0011). Trường lọc được = khóa của SortMap (whitelist sẵn có) nên không mở
// thêm dữ liệu ngoài những gì danh sách đã cho sắp xếp; vẫn chạy SAU bộ lọc quyền/phạm vi của handler.

/// <summary>
/// Một điều kiện lọc. Cú pháp tham số <c>Filter</c>: <c>field~text</c> (chứa), <c>field=a|b</c> (bằng một trong),
/// <c>field&gt;=x</c>, <c>field&lt;=y</c>. Ngày dạng <c>yyyy-MM-dd</c> (giờ Việt Nam), thời điểm ISO 8601, số dấu chấm.
/// </summary>
public sealed partial record ListFilter(string Field, string Op, string Value)
{
    public const string Contains = "~";
    public const string In = "=";
    public const string AtLeast = ">=";
    public const string AtMost = "<=";

    [GeneratedRegex(@"^\s*([A-Za-z][A-Za-z0-9_.]*)\s*(~|>=|<=|=)(.*)$", RegexOptions.Singleline)]
    private static partial Regex Pattern();

    public static ListFilter? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var m = Pattern().Match(raw);
        return m.Success ? new ListFilter(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value.Trim()) : new ListFilter(raw.Trim(), "?", "");
    }

    /// <summary>Tối đa 20 điều kiện; điều kiện rỗng bị bỏ.</summary>
    public static IReadOnlyList<ListFilter> ParseAll(IEnumerable<string>? raw) =>
        (raw ?? []).Select(Parse).OfType<ListFilter>().Where(f => f.Value.Length > 0 || f.Op == "?").Take(20).ToList();
}

/// <param name="Kind">Text, Enum, Bool, Date, DateTime, Number, Guid.</param>
/// <param name="Options">Giá trị hợp lệ của trường Enum.</param>
public sealed record ListField(string Name, string Kind, IReadOnlyList<string>? Options);

public static class SortMaps
{
    /// <summary>Tạo SortMap cho truy vấn kiểu ẩn danh (vd join nhiều bảng) – suy ra T từ truy vấn.</summary>
    public static SortMap<T> For<T>(IQueryable<T> _) => new();
}

public static class ListFilters
{
    public static ListField? Describe(string name, Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        if (t == typeof(string)) return new ListField(name, "Text", null);
        if (t.IsEnum) return new ListField(name, "Enum", Enum.GetNames(t));
        if (t == typeof(bool)) return new ListField(name, "Bool", null);
        if (t == typeof(DateOnly)) return new ListField(name, "Date", null);
        if (t == typeof(DateTimeOffset) || t == typeof(DateTime)) return new ListField(name, "DateTime", null);
        if (t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(decimal) || t == typeof(double)) return new ListField(name, "Number", null);
        if (t == typeof(Guid)) return new ListField(name, "Guid", null);
        return null;
    }

    /// <summary>Áp các điều kiện (VÀ). Trường không có trong SortMap hoặc giá trị sai kiểu → 400.</summary>
    public static Result<IQueryable<T>> ApplyFilters<T>(this IQueryable<T> query, IReadOnlyList<ListFilter> filters, SortMap<T> map)
    {
        foreach (var filter in filters)
        {
            if (!map.TryGet(filter.Field, out var key) || Describe(filter.Field, key.ReturnType) is not { } field)
                return Invalid("INVALID_FILTER_FIELD", filter.Field,
                    Texts.F("Không lọc được theo '{0}'. Trường cho phép: {1}.", filter.Field, string.Join(", ", map.Fields)));
            var predicate = Build(key, field, filter);
            if (predicate.IsFailure) return predicate.Error;
            query = query.Where((Expression<Func<T, bool>>)predicate.Value);
        }
        return Result.Success(query);
    }

    private static Result<LambdaExpression> Build(LambdaExpression key, ListField field, ListFilter filter)
    {
        var body = key.Body;
        var type = body.Type;
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        Expression? test = null;

        switch (field.Kind, filter.Op)
        {
            case ("Text", ListFilter.Contains):
                test = Expression.AndAlso(Expression.NotEqual(body, Expression.Constant(null, type)),
                    Expression.Call(body, typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!, Param(filter.Value, typeof(string))));
                break;
            case (_, ListFilter.In):
                foreach (var raw in filter.Value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!TryConvert(underlying, raw, upperBound: false, out var value)) return Bad(filter);
                    var eq = Expression.Equal(body, Param(value, type));
                    test = test is null ? eq : Expression.OrElse(test, eq);
                }
                break;
            case ("Date" or "DateTime" or "Number", ListFilter.AtLeast or ListFilter.AtMost):
                var upper = filter.Op == ListFilter.AtMost;
                if (!TryConvert(underlying, filter.Value, upper, out var bound)) return Bad(filter);
                var constant = Param(bound, type);
                // Ngày nhập không có giờ cho cột thời điểm: "đến ngày D" = trước 00:00 ngày D+1 (giờ Việt Nam) – quy ước [đầu, cuối) D16.
                test = upper && field.Kind == "DateTime" && IsDateOnly(filter.Value)
                    ? Expression.LessThan(body, constant)
                    : upper ? Expression.LessThanOrEqual(body, constant) : Expression.GreaterThanOrEqual(body, constant);
                break;
        }

        if (test is null) return Bad(filter);
        return Expression.Lambda(test, key.Parameters);
    }

    /// <summary>
    /// Giá trị lọc dạng tham số SQL (truy cập thuộc tính của đối tượng giữ giá trị) thay cho hằng số: EF Core và SQL Server dùng lại câu lệnh và kế hoạch
    /// thực thi cho mọi giá trị lọc (Expression.Constant làm mỗi giá trị sinh một câu SQL và một kế hoạch mới).
    /// </summary>
    private static Expression Param(object? value, Type type)
    {
        var holder = Activator.CreateInstance(typeof(Box<>).MakeGenericType(type), [value])!; // mảng tường minh: value null vẫn là một đối số
        return Expression.Property(Expression.Constant(holder), nameof(Box<int>.Value));
    }

    private sealed class Box<T>(T value)
    {
        public T Value { get; } = value;
    }

    private static bool IsDateOnly(string raw) => DateOnly.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static bool TryConvert(Type t, string raw, bool upperBound, out object? value)
    {
        var c = CultureInfo.InvariantCulture;
        value = null;
        if (t == typeof(string)) { value = raw; return true; }
        if (t.IsEnum) { var ok = Enum.TryParse(t, raw, true, out value) && Enum.IsDefined(t, value!) && !int.TryParse(raw, out _); return ok; }
        if (t == typeof(bool)) { var ok = bool.TryParse(raw, out var b); value = b; return ok; }
        if (t == typeof(Guid)) { var ok = Guid.TryParse(raw, out var g); value = g; return ok; }
        if (t == typeof(DateOnly)) { var ok = DateOnly.TryParseExact(raw, "yyyy-MM-dd", c, DateTimeStyles.None, out var d); value = d; return ok; }
        if (t == typeof(DateTimeOffset))
        {
            if (DateOnly.TryParseExact(raw, "yyyy-MM-dd", c, DateTimeStyles.None, out var day))
            {
                value = EmsTime.StartOfLocalDayUtc(upperBound ? day.AddDays(1) : day);
                return true;
            }
            var ok = DateTimeOffset.TryParse(raw, c, DateTimeStyles.RoundtripKind, out var o);
            value = o.ToUniversalTime();
            return ok;
        }
        if (t == typeof(DateTime)) { var ok = DateTime.TryParse(raw, c, DateTimeStyles.RoundtripKind, out var dt); value = dt; return ok; }
        if (t == typeof(int)) { var ok = int.TryParse(raw, NumberStyles.Integer, c, out var i); value = i; return ok; }
        if (t == typeof(long)) { var ok = long.TryParse(raw, NumberStyles.Integer, c, out var l); value = l; return ok; }
        if (t == typeof(short)) { var ok = short.TryParse(raw, NumberStyles.Integer, c, out var s); value = s; return ok; }
        if (t == typeof(decimal)) { var ok = decimal.TryParse(raw, NumberStyles.Number, c, out var m); value = m; return ok; }
        if (t == typeof(double)) { var ok = double.TryParse(raw, NumberStyles.Float, c, out var d2); value = d2; return ok; }
        return false;
    }

    private static Result<LambdaExpression> Bad(ListFilter filter) =>
        Invalid("INVALID_FILTER_VALUE", filter.Field, Texts.F("Điều kiện lọc '{0}{1}{2}' không hợp lệ.", filter.Field, filter.Op, filter.Value));

    private static Error Invalid(string code, string field, string message) =>
        Error.Validation(code, message, new Dictionary<string, string[]> { ["filter"] = [$"{field}: {message}"] });
}
