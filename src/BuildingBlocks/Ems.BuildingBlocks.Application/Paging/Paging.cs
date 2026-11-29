using System.Linq.Expressions;

namespace Ems.BuildingBlocks.Application.Paging;

/// <summary>Tham số phân trang (tài liệu 03: Page_Number, Page_Size có giới hạn, Sort_By trong danh sách cho phép).</summary>
public sealed record PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 200;

    public PageRequest(int? pageNumber = null, int? pageSize = null, string? sortBy = null, IReadOnlyList<ListFilter>? filters = null)
    {
        Filters = filters ?? [];
        PageNumber = Math.Max(1, pageNumber ?? 1);
        PageSize = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
        SortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
    }

    private PageRequest(int pageSize, string? sortBy, IReadOnlyList<ListFilter>? filters)
    {
        Filters = filters ?? [];
        PageNumber = 1;
        PageSize = pageSize;
        SortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
    }

    /// <summary>
    /// Một trang lớn cho bộ xuất tệp (chỉ mã máy chủ gọi, không nhận từ người dùng): lấy tối đa <paramref name="rows"/> dòng trong một lần chạy truy vấn
    /// danh sách, thay vì lặp từng trang 200 dòng (mỗi trang chạy lại kiểm quyền, COUNT và OFFSET).
    /// </summary>
    public static PageRequest ForExport(int rows, string? sortBy, IReadOnlyList<ListFilter>? filters) => new(Math.Max(1, rows), sortBy, filters);

    public int PageNumber { get; }
    public int PageSize { get; }

    /// <summary>Dạng <c>code,-name</c>: dấu trừ là giảm dần.</summary>
    public string? SortBy { get; }

    public int Skip => (PageNumber - 1) * PageSize;

    /// <summary>Lọc theo cột (2026-11-28): áp trên các trường của <see cref="SortMap{T}"/> – xem <see cref="ListFilter"/>.</summary>
    public IReadOnlyList<ListFilter> Filters { get; }
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    /// <summary>Các cột lọc/sắp xếp được của danh sách (tên, kiểu, giá trị) – để giao diện dựng ô lọc trên cột và tìm nâng cao.</summary>
    public IReadOnlyList<ListField>? Fields { get; init; }
}

/// <summary>Danh sách trường được phép sắp xếp (whitelist) cho một loại entity.</summary>
public sealed class SortMap<T>
{
    private readonly Dictionary<string, LambdaExpression> _keys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Chuỗi sắp xếp mặc định khi người gọi không truyền Sort_By.</summary>
    public string DefaultSort { get; private set; } = string.Empty;

    public SortMap<T> Add<TKey>(string name, Expression<Func<T, TKey>> key)
    {
        _keys[name] = key;
        return this;
    }

    public SortMap<T> Default(string sortBy)
    {
        DefaultSort = sortBy;
        return this;
    }

    public IReadOnlyCollection<string> Fields => _keys.Keys;

    /// <summary>Mô tả các trường để lọc theo cột (kiểu suy từ biểu thức khóa).</summary>
    public IReadOnlyList<ListField> Describe() =>
        _keys.Select(k => ListFilters.Describe(k.Key, k.Value.ReturnType)).OfType<ListField>().ToList();

    internal bool TryGet(string name, out LambdaExpression key) => _keys.TryGetValue(name, out key!);
}
