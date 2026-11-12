namespace Ems.SharedKernel.Time;

/// <summary>
/// Quy đổi thời gian (NFR-TIME-001): lưu UTC, ngày nghiệp vụ theo Asia/Ho_Chi_Minh.
/// Luôn nhận <see cref="TimeProvider"/> được inject, không gọi DateTime.Now (AGENTS.md quy tắc 14).
/// </summary>
public static class EmsTime
{
    public const string VietnamTimeZoneId = "Asia/Ho_Chi_Minh";

    private static readonly Lazy<TimeZoneInfo> VietnamZone = new(() => TimeZoneInfo.FindSystemTimeZoneById(VietnamTimeZoneId));

    public static TimeZoneInfo Vietnam => VietnamZone.Value;

    /// <summary>Ngày hiện tại theo giờ Việt Nam.</summary>
    public static DateOnly GetLocalToday(this TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Vietnam).DateTime);

    /// <summary>Thời điểm UTC của 00:00 ngày <paramref name="date"/> theo giờ Việt Nam – mốc đầu của khoảng [ngày, …).</summary>
    public static DateTimeOffset StartOfLocalDayUtc(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Vietnam.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Ngày nghiệp vụ (giờ Việt Nam) của một thời điểm UTC.</summary>
    public static DateOnly ToLocalDate(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Vietnam).DateTime);

    public static bool IsValidTimeZone(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _);
}
