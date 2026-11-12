using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Paging;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;

namespace Ems.UnitTests.Core;

public class SharedKernelTests
{
    [Fact]
    public void Result_failure_does_not_expose_value()
    {
        Result<int> result = Error.NotFound("X_NOT_FOUND", "x");
        Assert.True(result.IsFailure);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Result_map_and_bind_short_circuit_on_failure()
    {
        Result<int> ok = 2;
        Assert.Equal(4, ok.Map(x => x * 2).Value);

        Result<int> failed = CommonErrors.Forbidden;
        Assert.Equal("ACCESS_DENIED", failed.Bind(x => Result.Success(x.ToString())).Error.Code);
    }

    [Fact]
    public void DatePeriod_is_half_open_from_inclusive_to_exclusive_D16()
    {
        var period = DatePeriod.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1));
        Assert.True(period.Contains(new DateOnly(2026, 1, 1)));
        Assert.True(period.Contains(new DateOnly(2026, 1, 31)));
        Assert.False(period.Contains(new DateOnly(2026, 2, 1)));
    }

    [Fact]
    public void DatePeriod_rejects_end_not_after_start()
    {
        var ex = Assert.Throws<DomainException>(() => DatePeriod.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1)));
        Assert.Equal(ErrorType.Validation, ex.Error.Type);
    }

    [Fact]
    public void DatePeriod_open_end_overlaps_later_period()
    {
        var open = DatePeriod.Create(new DateOnly(2026, 1, 1), null);
        var later = DatePeriod.Create(new DateOnly(2030, 1, 1), new DateOnly(2030, 2, 1));
        Assert.True(open.Overlaps(later));
    }

    private enum Light { Red, Green, Yellow }

    [Fact]
    public void StateMachine_allows_listed_and_blocks_unlisted_transitions()
    {
        var machine = new StateMachine<Light>("LIGHT").Allow(Light.Red, Light.Green).Allow(Light.Green, Light.Yellow);

        Assert.Equal(Light.Green, machine.Move(Light.Red, Light.Green));
        var ex = Assert.Throws<DomainException>(() => machine.Move(Light.Red, Light.Yellow));
        Assert.Equal("LIGHT_INVALID_STATUS_TRANSITION", ex.Error.Code);
        Assert.Equal(ErrorType.Conflict, ex.Error.Type);
    }

    [Fact]
    public void PageRequest_clamps_page_size_to_200()
    {
        var page = new PageRequest(0, 5000, " code ");
        Assert.Equal(1, page.PageNumber);
        Assert.Equal(PageRequest.MaxPageSize, page.PageSize);
        Assert.Equal("code", page.SortBy);
    }

    private sealed record Row(string Code, int Rank);

    [Fact]
    public void ApplySort_supports_multiple_fields_and_descending()
    {
        var map = new SortMap<Row>().Add("code", r => r.Code).Add("rank", r => r.Rank).Default("code");
        var rows = new[] { new Row("B", 1), new Row("A", 1), new Row("C", 2) }.AsQueryable();

        var sorted = rows.ApplySort("-rank,code", map);

        Assert.True(sorted.IsSuccess);
        Assert.Equal(["C", "A", "B"], sorted.Value.Select(r => r.Code).ToArray());
    }

    [Fact]
    public void ApplySort_rejects_field_outside_whitelist()
    {
        var map = new SortMap<Row>().Add("code", r => r.Code).Default("code");
        var sorted = new[] { new Row("A", 1) }.AsQueryable().ApplySort("password", map);

        Assert.Equal("INVALID_SORT_FIELD", sorted.Error.Code);
    }

    [Theory]
    [InlineData("EquipmentCertificate", "EQUIPMENT_CERTIFICATE")]
    [InlineData("Department", "DEPARTMENT")]
    public void ToCode_converts_pascal_case(string name, string expected) => Assert.Equal(expected, CommonErrors.ToCode(name));
}
