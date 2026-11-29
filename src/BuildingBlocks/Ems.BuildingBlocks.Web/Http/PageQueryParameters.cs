using Ems.BuildingBlocks.Application.Paging;
using Microsoft.AspNetCore.Mvc;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>
/// Tham số phân trang dùng với <c>[AsParameters]</c>; tên theo tài liệu 03: Page_Number, Page_Size, Sort_By.
/// Lớp danh sách của từng tài nguyên kế thừa lớp này và thêm bộ lọc.
/// </summary>
public class PageQueryParameters
{
    [FromQuery(Name = "Page_Number")]
    public int? PageNumber { get; set; }

    [FromQuery(Name = "Page_Size")]
    public int? PageSize { get; set; }

    /// <summary>Vd <c>code,-name</c>.</summary>
    [FromQuery(Name = "Sort_By")]
    public string? SortBy { get; set; }

    [FromQuery(Name = "Search")]
    public string? Search { get; set; }

    /// <summary>Lọc theo cột, lặp được: <c>Filter=name~an</c>, <c>Filter=status=Active|Draft</c>, <c>Filter=createdAt>=2026-01-01</c>.</summary>
    [FromQuery(Name = "Filter")]
    public string[]? Filter { get; set; }

    public PageRequest ToPageRequest() => new(PageNumber, PageSize, SortBy, ListFilter.ParseAll(Filter));
}
