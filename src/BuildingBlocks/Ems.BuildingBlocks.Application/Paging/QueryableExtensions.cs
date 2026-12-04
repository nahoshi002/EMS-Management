using System.Linq.Expressions;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.BuildingBlocks.Application.Paging;

public static class QueryableExtensions
{
    public static IQueryable<T> WhereIf<T>(this IQueryable<T> query, bool condition, Expression<Func<T, bool>> predicate) =>
        condition ? query.Where(predicate) : query;

    /// <summary>Áp dụng Sort_By theo whitelist; trường không hỗ trợ → lỗi 400 <c>INVALID_SORT_FIELD</c>.</summary>
    public static Result<IQueryable<T>> ApplySort<T>(this IQueryable<T> query, string? sortBy, SortMap<T> map)
    {
        var spec = string.IsNullOrWhiteSpace(sortBy) ? map.DefaultSort : sortBy;
        IOrderedQueryable<T>? ordered = null;

        foreach (var raw in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var descending = raw.StartsWith('-');
            var name = raw.TrimStart('-', '+');
            if (!map.TryGet(name, out var key))
            {
                return Result.Failure<IQueryable<T>>(Error.Validation(
                    "INVALID_SORT_FIELD",
                    Texts.F("Không hỗ trợ sắp xếp theo '{0}'. Trường cho phép: {1}.", name, string.Join(", ", map.Fields)),
                    new Dictionary<string, string[]> { ["sort_By"] = [Texts.F("Trường '{0}' không được phép.", name)] }));
            }

            ordered = Order(ordered ?? query, key, descending, isFirst: ordered is null);
        }

        return Result.Success<IQueryable<T>>(ordered ?? query);
    }

    /// <summary>Đếm tổng, cắt trang và chiếu sang DTO.</summary>
    public static async Task<PagedResult<TOut>> ToPagedResultAsync<T, TOut>(
        this IQueryable<T> query, PageRequest page, Expression<Func<T, TOut>> selector, CancellationToken cancellationToken)
    {
        var total = await query.CountAsync(cancellationToken);
        var items = await query.Skip(page.Skip).Take(page.PageSize).Select(selector).ToListAsync(cancellationToken);
        return new PagedResult<TOut>(items, page.PageNumber, page.PageSize, total);
    }

    /// <summary>Sắp xếp + phân trang + chiếu trong một lời gọi; dùng cho mọi API danh sách.</summary>
    public static async Task<Result<PagedResult<TOut>>> ToPageAsync<T, TOut>(
        this IQueryable<T> query, PageRequest page, SortMap<T> sort, Expression<Func<T, TOut>> selector,
        CancellationToken cancellationToken)
    {
        var filtered = query.ApplyFilters(page.Filters, sort);
        if (filtered.IsFailure) return Result.Failure<PagedResult<TOut>>(filtered.Error);
        var sorted = filtered.Value.ApplySort(page.SortBy, sort);
        if (sorted.IsFailure) return Result.Failure<PagedResult<TOut>>(sorted.Error);
        return await sorted.Value.ToPagedResultAsync(page, selector, cancellationToken) with { Fields = sort.Describe() };
    }

    private static IOrderedQueryable<T> Order<T>(IQueryable<T> source, LambdaExpression key, bool descending, bool isFirst)
    {
        var method = (isFirst, descending) switch
        {
            (true, false) => nameof(Queryable.OrderBy),
            (true, true) => nameof(Queryable.OrderByDescending),
            (false, false) => nameof(Queryable.ThenBy),
            _ => nameof(Queryable.ThenByDescending),
        };
        var call = Expression.Call(typeof(Queryable), method, [typeof(T), key.ReturnType], source.Expression, Expression.Quote(key));
        return (IOrderedQueryable<T>)source.Provider.CreateQuery<T>(call);
    }
}
