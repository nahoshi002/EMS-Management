using Ems.BuildingBlocks.Application.Paging;
using Ems.Modules.Organization.Application.Departments;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Core;

/// <summary>
/// Lọc theo cột (chốt 2026-11-28, ADR-0011): cú pháp Filter, chỉ trường trong SortMap (whitelist), chứa / một trong / khoảng,
/// kết hợp với Search và bộ lọc riêng, trả danh sách cột lọc được cho giao diện.
/// </summary>
public sealed class ListFilterTests : IDisposable
{
    private readonly TestApp _app = new();

    [Theory]
    [InlineData("name~Nội", "name", "~", "Nội")]
    [InlineData("status=Active|Draft", "status", "=", "Active|Draft")]
    [InlineData("effectiveFrom>=2026-01-01", "effectiveFrom", ">=", "2026-01-01")]
    [InlineData(" createdAt <= 2026-02-01 ", "createdAt", "<=", "2026-02-01")]
    public void Filter_syntax_is_parsed(string raw, string field, string op, string value) =>
        Assert.Equal(new ListFilter(field, op, value), ListFilter.Parse(raw));

    [Fact]
    public void Empty_conditions_are_dropped_and_count_is_capped() =>
        Assert.Equal(20, ListFilter.ParseAll(Enumerable.Range(0, 30).Select(i => $"name~{i}").Append("code~").Append("")).Count);

    private async Task Seed()
    {
        await _app.Send(new CreateDepartmentCommand("KNOI", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null));
        await _app.Send(new CreateDepartmentCommand("KNGOAI", "Khoa Ngoại", null, null, new DateOnly(2024, 6, 1), null, null));
        await _app.Send(new CreateDepartmentCommand("PTC", "Phòng Tổ chức", null, null, new DateOnly(2026, 1, 1), null, null));
    }

    private async Task<string[]> Codes(params string[] filters)
    {
        var result = await _app.Send(new ListDepartmentsQuery(new PageRequest(1, 50, "code", ListFilter.ParseAll(filters)), null, null, null, null, null));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        return result.Value.Items.Select(d => d.Code).ToArray();
    }

    [Fact]
    public async Task Contains_in_and_ranges_combine_with_and()
    {
        await Seed();
        Assert.Equal(["KNGOAI", "KNOI"], await Codes("name~Khoa"));
        Assert.Equal(["KNOI"], await Codes("name~Khoa", "effectiveFrom<=2022-12-31"));
        Assert.Equal(["KNGOAI", "PTC"], await Codes("effectiveFrom>=2024-01-01"));
        Assert.Equal(["KNGOAI", "KNOI", "PTC"], await Codes("status=Draft|Active"));
        Assert.Empty(await Codes("status=Active"));
        Assert.Empty(await Codes("code~zzqq"));
    }

    [Fact]
    public async Task Unknown_fields_and_bad_values_are_rejected_and_fields_are_described()
    {
        await Seed();
        Task<string> Error(string filter) => _app.Send(new ListDepartmentsQuery(new PageRequest(1, 20, null, ListFilter.ParseAll([filter])), null, null, null, null, null))
            .ContinueWith(t => t.Result.Error.Code);
        Assert.Equal("INVALID_FILTER_FIELD", await Error("managerEmployeeId=00000000-0000-0000-0000-000000000001")); // không có trong SortMap
        Assert.Equal("INVALID_FILTER_FIELD", await Error("khong hop le"));
        Assert.Equal("INVALID_FILTER_VALUE", await Error("status=Dang_Chay"));
        Assert.Equal("INVALID_FILTER_VALUE", await Error("effectiveFrom>=28/11/2026"));
        Assert.Equal("INVALID_FILTER_VALUE", await Error("status~Act")); // trạng thái không lọc kiểu "chứa"

        var page = (await _app.Send(new ListDepartmentsQuery(new PageRequest(), null, null, null, null, null))).Value;
        Assert.Contains(page.Fields!, f => f is { Name: "name", Kind: "Text" });
        Assert.Contains(page.Fields!, f => f.Name == "status" && f.Kind == "Enum" && f.Options!.Contains("Active"));
        Assert.Contains(page.Fields!, f => f is { Name: "effectiveFrom", Kind: "Date" });
    }

    public void Dispose() => _app.Dispose();
}
