using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.TimeAttendance.Domain;

// KT-05 / GĐ 7 – chốt 2026-11-14: chấm công trên app di động bằng định vị GPS. Nhiều vùng chấm công, mỗi vùng có bán kính (mặc định 200 m);
// ở trong bất kỳ vùng đang dùng nào → lượt được nhận ngay thành lượt gốc (nguồn "Mobile"). Ngoài vùng, vị trí giả lập hoặc không có vị trí →
// VẪN ghi nhận nhưng chờ quản lý duyệt (không chặn). Không gắn tài khoản với một điện thoại.

/// <summary>Vùng chấm công bằng điện thoại: tâm (vĩ độ, kinh độ) và bán kính tính bằng mét.</summary>
public sealed partial class AttendanceGeofence
{
    public const int DefaultRadiusMeters = 200;

    public static AttendanceGeofence Create(Guid companyId, string code, string name, decimal latitude, decimal longitude, int radiusMeters,
        Guid? departmentId)
    {
        var zone = new AttendanceGeofence
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 50).Trim(),
            Status = AttendanceGeofenceStatus.Active,
        };
        zone.Update(name, latitude, longitude, radiusMeters, departmentId);
        return zone;
    }

    public bool IsActive => Status == AttendanceGeofenceStatus.Active;

    public void Update(string name, decimal latitude, decimal longitude, int radiusMeters, Guid? departmentId)
    {
        Guard.Against(latitude is < -90 or > 90, MobilePunchErrors.LatitudeInvalid);
        Guard.Against(longitude is < -180 or > 180, MobilePunchErrors.LongitudeInvalid);
        Guard.Against(radiusMeters is < 10 or > 5000, MobilePunchErrors.RadiusInvalid);
        Name = Guard.Required(name, "name", 200).Trim();
        Latitude = decimal.Round(latitude, 6);
        Longitude = decimal.Round(longitude, 6);
        RadiusMeters = radiusMeters;
        DepartmentId = departmentId;
    }

    public void SetActive(bool active) => Status = active ? AttendanceGeofenceStatus.Active : AttendanceGeofenceStatus.Inactive;

    public double DistanceTo(decimal latitude, decimal longitude) => GeoDistance.Meters(Latitude, Longitude, latitude, longitude);
}

/// <summary>Khoảng cách mặt cầu (công thức haversine, bán kính Trái Đất 6 371 km) – sai số không đáng kể ở cự ly vài km.</summary>
public static class GeoDistance
{
    private const double EarthRadiusMeters = 6_371_000;

    public static double Meters(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
    {
        static double Rad(decimal degrees) => (double)degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}

/// <summary>Vị trí điện thoại gửi kèm lượt chấm.</summary>
public sealed record PunchLocation(decimal? Latitude, decimal? Longitude, int? AccuracyMeters, bool IsMocked);

/// <summary>Kết quả đối chiếu vị trí với các vùng: vùng gần nhất, khoảng cách, có nằm trong vùng không, lý do cần duyệt.</summary>
public sealed record GeofenceMatch(Guid? GeofenceId, int? DistanceMeters, bool Inside, string? ReviewReason)
{
    public const string OutsideZone = "Outside_Zone";
    public const string Mocked = "Mocked_Location";
    public const string NoLocation = "No_Location";
    public const string NoZone = "No_Zone";

    /// <summary>
    /// Trong vùng = khoảng cách tới tâm ≤ bán kính của một vùng đang dùng. Vị trí giả lập luôn cần duyệt dù toạ độ trong vùng; chưa khai báo vùng nào
    /// thì mọi lượt cần duyệt (không có căn cứ xác nhận vị trí).
    /// </summary>
    public static GeofenceMatch Evaluate(PunchLocation location, IReadOnlyCollection<AttendanceGeofence> zones)
    {
        if (location.Latitude is not { } lat || location.Longitude is not { } lon) return new(null, null, false, NoLocation);
        var active = zones.Where(z => z.IsActive).ToList();
        if (active.Count == 0) return new(null, null, false, NoZone);
        var nearest = active.Select(z => (Zone: z, Distance: z.DistanceTo(lat, lon)))
            .OrderBy(x => x.Distance - x.Zone.RadiusMeters).First(); // ưu tiên vùng chứa điểm (khoảng cách trừ bán kính nhỏ nhất)
        var inside = nearest.Distance <= nearest.Zone.RadiusMeters;
        var distance = (int)Math.Round(nearest.Distance);
        if (location.IsMocked) return new(nearest.Zone.Id, distance, false, Mocked);
        return new(nearest.Zone.Id, distance, inside, inside ? null : OutsideZone);
    }
}

/// <summary>Lượt chấm công từ điện thoại. Accepted luôn gắn một lượt gốc (Attendance_Raw); Pending_Review chưa tính công tới khi được duyệt.</summary>
public sealed partial class MobilePunch
{
    /// <summary>Nguồn lượt gốc của app (chống trùng theo nguồn + mã sự kiện = mã lượt của app).</summary>
    public const string RawSource = "Mobile";

    public static MobilePunch Record(Guid companyId, Guid employeeId, string clientEventId, DateTimeOffset receivedAt, DateTimeOffset? clientTime,
        PunchLocation location, GeofenceMatch match, string? deviceInfo)
    {
        Guard.Against(location.Latitude is < -90 or > 90, MobilePunchErrors.LatitudeInvalid);
        Guard.Against(location.Longitude is < -180 or > 180, MobilePunchErrors.LongitudeInvalid);
        return new MobilePunch
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            ClientEventId = Guard.Required(clientEventId, "clientEventId", 100).Trim(),
            OccurredAt = receivedAt.ToUniversalTime(),
            ClientTime = clientTime?.ToUniversalTime(),
            Latitude = location.Latitude is { } lat ? decimal.Round(lat, 6) : null,
            Longitude = location.Longitude is { } lon ? decimal.Round(lon, 6) : null,
            AccuracyMeters = location.AccuracyMeters is { } a ? Math.Clamp(a, 0, 100_000) : null,
            IsMocked = location.IsMocked,
            AttendanceGeofenceId = match.GeofenceId,
            DistanceMeters = match.DistanceMeters,
            ReviewReason = match.ReviewReason,
            DeviceInfo = Truncate(deviceInfo, 200),
            Status = match.Inside ? MobilePunchStatus.Accepted : MobilePunchStatus.Pending_Review,
        };
    }

    public bool IsPending => Status == MobilePunchStatus.Pending_Review;

    /// <summary>Gắn lượt gốc vừa tạo (khi nhận trong vùng hoặc khi duyệt).</summary>
    public void LinkRaw(Guid rawId) => AttendanceRawId = rawId;

    /// <summary>Quản lý chấp nhận lượt ngoài vùng → tạo lượt gốc với thời điểm nhận ban đầu.</summary>
    public void Approve(Guid reviewerUserId, DateTimeOffset at, string? note)
    {
        Guard.Against(!IsPending, MobilePunchErrors.NotPending);
        Status = MobilePunchStatus.Accepted;
        Review(reviewerUserId, at, note);
    }

    /// <summary>Loại lượt (không tính công); bắt buộc ghi lý do.</summary>
    public void Reject(Guid reviewerUserId, DateTimeOffset at, string note)
    {
        Guard.Against(!IsPending, MobilePunchErrors.NotPending);
        Guard.Against(string.IsNullOrWhiteSpace(note), MobilePunchErrors.RejectNoteRequired);
        Status = MobilePunchStatus.Rejected;
        Review(reviewerUserId, at, note);
    }

    /// <summary>Cùng lượt app gửi lại (mất mạng rồi gửi lại): cùng nhân viên – trả lượt đã có.</summary>
    public bool SameEmployee(Guid employeeId) => EmployeeId == employeeId;

    private void Review(Guid reviewerUserId, DateTimeOffset at, string? note)
    {
        ReviewedByUserId = Guard.Required(reviewerUserId, "reviewerUserId");
        ReviewedAt = at;
        ReviewNote = Guard.Optional(note, "note", 500)?.Trim();
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var v && v.Length > max ? v[..max] : value.Trim();
}

public static class MobilePunchErrors
{
    public static readonly Error LatitudeInvalid = Error.Validation("latitude", "Vĩ độ trong khoảng −90 đến 90.");

    public static readonly Error LongitudeInvalid = Error.Validation("longitude", "Kinh độ trong khoảng −180 đến 180.");

    public static readonly Error RadiusInvalid = Error.Validation("radiusMeters", "Bán kính từ 10 đến 5 000 mét.");

    public static readonly Error GeofenceCodeExists = Error.Conflict("TIME_GEOFENCE_CODE_EXISTS", "Mã vùng chấm công đã tồn tại.");

    public static readonly Error NoEmployee = Error.Forbidden("TIME_MOBILE_PUNCH_NO_EMPLOYEE",
        "Tài khoản chưa gắn với hồ sơ nhân viên nên không chấm công được.");

    public static readonly Error ClientEventReused = Error.Conflict("TIME_MOBILE_PUNCH_EVENT_REUSED", "Mã lượt chấm đã được dùng cho nhân viên khác.");

    // 2026-12-11: tạm tắt chấm công ngoài vùng – công tắc Attendance:MobilePunch:AllowOutsideZone (mặc định tắt) → chặn, không ghi lượt.
    public static Error OutsideZoneBlocked(GeofenceMatch match) => match.ReviewReason switch
    {
        GeofenceMatch.Mocked => Error.Conflict("TIME_MOBILE_PUNCH_MOCKED", "Điện thoại đang dùng vị trí giả lập nên không chấm công được."),
        GeofenceMatch.NoLocation => Error.Conflict("TIME_MOBILE_PUNCH_NO_LOCATION", "Không lấy được vị trí. Bật định vị (GPS) rồi chấm lại."),
        GeofenceMatch.NoZone => Error.Conflict("TIME_MOBILE_PUNCH_NO_ZONE", "Chưa khai báo vùng chấm công nào. Liên hệ quản trị chấm công."),
        _ => Error.Conflict("TIME_MOBILE_PUNCH_OUTSIDE_ZONE", match.DistanceMeters is { } m
            ? Texts.F("Bạn đang ở ngoài vùng chấm công (cách vùng gần nhất khoảng {0} m). Vào trong vùng rồi chấm lại.", m)
            : "Bạn đang ở ngoài vùng chấm công. Vào trong vùng rồi chấm lại."),
    };

    public static readonly Error NotPending = Error.Conflict("TIME_MOBILE_PUNCH_NOT_PENDING", "Lượt chấm không còn chờ duyệt.");

    public static readonly Error RejectNoteRequired = Error.Validation("note", "Nhập lý do loại lượt chấm.");

    public static readonly Error SelfReview = Error.Forbidden("TIME_MOBILE_PUNCH_SELF_REVIEW", "Không tự duyệt lượt chấm công của chính mình (BR-WF-01).");
}
