using System.Globalization;
using Ems.BuildingBlocks.Application.Paging;
using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Exports;

/// <summary>Bảng dữ liệu xuất: tên cột (theo sổ 06 khi có) và các dòng giá trị dạng chuỗi.</summary>
public sealed record ExportTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows);

/// <summary>
/// Bộ xuất cho một loại dữ liệu (FR-SYS-006 "xuất theo quyền"). Phân hệ sở hữu dữ liệu cài đặt và đăng ký; SYS lo định dạng,
/// giới hạn, nhật ký. Bộ xuất PHẢI áp cùng quyền, phạm vi và quyền trường như danh sách (SRS quy ước chung, FR-IAM-005).
/// </summary>
public interface IExportHandler
{
    /// <summary>Tên loại = tên thực thể trong sổ 06 (vd "Employee").</summary>
    string ExportType { get; }

    /// <summary>Tên hiển thị (tiêu đề tệp xlsx/pdf); mặc định = tên loại.</summary>
    string Title => ExportType;

    /// <summary>Quyền xem danh sách của loại dữ liệu (vd HR.Employee.Read) – thiếu thì từ chối.</summary>
    string RequiredPermission { get; }

    /// <summary>Tên tham số lọc hỗ trợ (giống tham số của API danh sách, vd Search, Status, Department_ID).</summary>
    IReadOnlyList<string> Filters { get; }

    /// <summary>Bộ xuất áp được tham số <c>Filter</c> (lọc theo cột, ADR-0011) – cùng whitelist SortMap với danh sách.</summary>
    bool SupportsColumnFilters => false;

    /// <summary>Lấy tối đa <paramref name="maxRows"/> + 1 dòng để SYS nhận biết vượt giới hạn.</summary>
    Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default);
}

/// <summary>Đọc tham số lọc dạng chuỗi; giá trị sai định dạng → lỗi Validation có tên tham số.</summary>
public sealed class ExportFilters(IReadOnlyDictionary<string, string?> values, IReadOnlyList<ListFilter>? columns = null)
{
    public IReadOnlyDictionary<string, string?> Values { get; } = values;

    /// <summary>Điều kiện lọc theo cột (tham số <c>Filter</c> lặp được), như màn danh sách.</summary>
    public IReadOnlyList<ListFilter> Columns { get; } = columns ?? [];

    public string? Text(string name) =>
        Values.FirstOrDefault(v => v.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value is { } s && !string.IsNullOrWhiteSpace(s)
            ? s.Trim()
            : null;

    public Result<Guid?> Guid(string name) =>
        Text(name) is not { } s ? Result.Success<Guid?>(null)
        : System.Guid.TryParse(s, out var g) ? Result.Success<Guid?>(g)
        : Invalid<Guid?>(name, "không phải mã hợp lệ");

    public Result<DateOnly?> Date(string name) =>
        Text(name) is not { } s ? Result.Success<DateOnly?>(null)
        : DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? Result.Success<DateOnly?>(d)
        : Invalid<DateOnly?>(name, "phải có dạng yyyy-MM-dd");

    public Result<TEnum?> Enum<TEnum>(string name) where TEnum : struct, System.Enum =>
        Text(name) is not { } s ? Result.Success<TEnum?>(null)
        : System.Enum.TryParse<TEnum>(s, ignoreCase: true, out var e) && System.Enum.IsDefined(e) ? Result.Success<TEnum?>(e)
        : Invalid<TEnum?>(name, $"phải là một trong {string.Join(", ", System.Enum.GetNames<TEnum>())}");

    private static Result<T> Invalid<T>(string name, string message) =>
        Result.Failure<T>(Error.Validation("EXPORT_FILTER_INVALID", Texts.F("Tham số {0} {1}.", name, message),
            new Dictionary<string, string[]> { [name] = [$"{name} {message}."] }));

    public static string? Format(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
