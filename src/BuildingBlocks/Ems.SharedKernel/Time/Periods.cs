using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.SharedKernel.Time;

/// <summary>
/// Khoảng ngày hiệu lực [From, To): gồm From, loại trừ To; To null là chưa có ngày kết thúc.
/// Quy ước khoảng nửa mở theo AGENTS.md (D16 – còn chờ chốt; đổi quy ước tại đây là đủ).
/// </summary>
public readonly record struct DatePeriod
{
    private DatePeriod(DateOnly from, DateOnly? to)
    {
        From = from;
        To = to;
    }

    public DateOnly From { get; }
    public DateOnly? To { get; }

    public static DatePeriod Create(DateOnly from, DateOnly? to, string field = "effectiveTo")
    {
        if (to is { } end && end <= from)
            throw new DomainException(Error.Validation(field, "Ngày kết thúc phải sau ngày bắt đầu."));
        return new DatePeriod(from, to);
    }

    public bool Contains(DateOnly date) => date >= From && (To is null || date < To);

    public bool Overlaps(DatePeriod other) => (To is null || other.From < To) && (other.To is null || From < other.To);
}

/// <summary>Khoảng thời điểm [From, To) theo UTC, dùng cho phân quyền có hiệu lực, ủy quyền…</summary>
public readonly record struct TimePeriod
{
    private TimePeriod(DateTimeOffset from, DateTimeOffset? to)
    {
        From = from;
        To = to;
    }

    public DateTimeOffset From { get; }
    public DateTimeOffset? To { get; }

    public static TimePeriod Create(DateTimeOffset from, DateTimeOffset? to, string field = "effectiveTo")
    {
        if (to is { } end && end <= from)
            throw new DomainException(Error.Validation(field, "Thời điểm kết thúc phải sau thời điểm bắt đầu."));
        return new TimePeriod(from, to);
    }

    public bool Contains(DateTimeOffset instant) => instant >= From && (To is null || instant < To);

    public bool Overlaps(TimePeriod other) => (To is null || other.From < To) && (other.To is null || From < other.To);
}
