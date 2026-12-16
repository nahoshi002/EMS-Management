using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;
using Ems.BuildingBlocks.Application.DataCorrection;

namespace Ems.BuildingBlocks.Application.Security;

/// <summary>
/// Bảng của một loại tài nguyên theo danh mục sinh từ sổ 06 (<see cref="ModelCatalog"/>). Chỉ tạo qua <see cref="RecordTables.Resolve"/> – tên schema/bảng/cột
/// luôn lấy từ danh mục, không bao giờ từ dữ liệu người dùng (LN-C17).
/// </summary>
/// <param name="Schema">Schema SQL (vd "Human_Resource").</param>
/// <param name="Table">Tên bảng = tên thực thể sổ 06 (vd "Payroll_Period"); dùng làm loại tài nguyên khi ghi "Access_Denied".</param>
/// <param name="KeyColumn">Cột khóa <c>&lt;Bảng&gt;_ID</c>.</param>
public sealed record RecordTable(string Schema, string Table, string KeyColumn)
{
    public const string CompanyColumn = "Company_ID";
}

/// <summary>
/// LN-C17 (AC12): kiểm một hồ sơ có thật trong công ty hay không, BỎ QUA phạm vi quyền – để phân biệt "ngoài phạm vi" (ghi "Access_Denied") với
/// "không tồn tại" (không ghi). Bản SQL Server ở BuildingBlocks.Infrastructure.
/// </summary>
public interface IRecordExistence
{
    /// <summary>true/false; null = không xác định được (vd CSDL không phải SQL Server) → pipeline không ghi gì.</summary>
    Task<bool?> ExistsInCompanyAsync(RecordTable table, Guid id, Guid companyId, CancellationToken cancellationToken = default);
}

/// <summary>Tra bảng theo loại tài nguyên của lỗi 404 (vd <c>CommonErrors.NotFound(nameof(PayrollPeriod))</c> → <c>Payroll.Payroll_Period</c>).</summary>
public static partial class RecordTables
{
    private static readonly Lazy<IReadOnlyDictionary<string, RecordTable>> ByName = new(Build);

    /// <summary>
    /// "PayrollPeriod", "Payroll_Period" hoặc "Payroll.Payroll_Period" → bảng; so khớp không phân biệt hoa thường, bỏ dấu gạch dưới. Chỉ nhận bảng có cột
    /// <c>&lt;Bảng&gt;_ID</c> và <c>Company_ID</c> trong danh mục; tên trùng ở hai schema → không nhận (không đoán).
    /// </summary>
    public static RecordTable? Resolve(string? resourceType)
    {
        if (string.IsNullOrWhiteSpace(resourceType)) return null;
        var name = resourceType.Contains('.') ? resourceType[(resourceType.LastIndexOf('.') + 1)..] : resourceType;
        return ByName.Value.GetValueOrDefault(Normalize(name));
    }

    /// <summary>Tên định danh SQL hợp lệ để ghép vào câu lệnh (chỉ chữ, số, gạch dưới) – kiểm lại cả khi đã lấy từ danh mục.</summary>
    public static bool IsSafeIdentifier(string value) => SafeIdentifier().IsMatch(value);

    private static string Normalize(string name) => name.Replace("_", string.Empty).ToUpperInvariant();

    private static Dictionary<string, RecordTable> Build()
    {
        var result = new Dictionary<string, RecordTable>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, table) in ModelCatalog.Tables)
        {
            var parts = key.Split('.');
            if (parts.Length != 2) continue;
            var keyColumn = parts[1] + "_ID";
            if (!table.Fields.ContainsKey(keyColumn) || !table.Fields.ContainsKey(RecordTable.CompanyColumn)) continue;
            if (!IsSafeIdentifier(parts[0]) || !IsSafeIdentifier(parts[1])) continue;
            var normalized = Normalize(parts[1]);
            if (!result.TryAdd(normalized, new RecordTable(parts[0], parts[1], keyColumn))) ambiguous.Add(normalized);
        }
        foreach (var name in ambiguous) result.Remove(name);
        return result;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,127}$")]
    private static partial Regex SafeIdentifier();
}

/// <summary>
/// LN-C17: lấy mã hồ sơ từ yêu cầu cho loại tài nguyên của lỗi 404. Quy ước (đơn giản, có chủ đích): thuộc tính <c>&lt;Tài nguyên&gt;Id</c> kiểu Guid
/// (vd "PayrollPeriodId", bỏ gạch dưới, không phân biệt hoa thường) nếu có, ngược lại thuộc tính <c>Id</c> kiểu Guid. Không có, hoặc giá trị rỗng → không xác định.
/// </summary>
public static class RequestResourceId
{
    private static readonly ConcurrentDictionary<(Type, string), PropertyInfo?> Cache = new();

    public static Guid? Find(object request, RecordTable table)
    {
        var property = Cache.GetOrAdd((request.GetType(), table.Table), static key => Locate(key.Item1, key.Item2));
        return property?.GetValue(request) switch
        {
            Guid id when id != Guid.Empty => id,
            _ => null,
        };
    }

    private static PropertyInfo? Locate(Type requestType, string table)
    {
        var properties = requestType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0 && (p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?)))
            .ToList();
        var named = table.Replace("_", string.Empty) + "Id";
        return properties.FirstOrDefault(p => string.Equals(p.Name, named, StringComparison.OrdinalIgnoreCase))
               ?? properties.FirstOrDefault(p => p.Name == "Id");
    }
}
