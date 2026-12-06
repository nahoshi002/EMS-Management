using System.Globalization;
using System.Net;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.TimeAttendance.Domain;

/// <summary>
/// Máy chấm công trong LAN (bảng mở rộng – chốt 2026-11-14: ZKTeco đẩy dữ liệu ADMS/iClock). Nhận diện theo số serial (duy nhất toàn hệ thống vì máy
/// không gửi mã công ty); có thể giới hạn IP/CIDR nguồn. Ngừng dùng = từ chối dữ liệu (máy giữ và gửi lại khi bật lại).
/// </summary>
public sealed partial class TimeClockDevice
{
    public static TimeClockDevice Create(Guid companyId, string serialNumber, string name, Guid? departmentId, int timeZoneOffsetMinutes,
        string? allowedAddress)
    {
        var device = new TimeClockDevice
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            SerialNumber = Guard.Required(serialNumber, "serialNumber", 50).Trim(),
            Status = TimeClockDeviceStatus.Active,
            ConnectionMode = TimeClockDeviceConnectionMode.Push, // cách cũ (chốt 2026-11-14); máy kết nối qua IP đặt bằng SetConnection
        };
        device.Update(name, departmentId, timeZoneOffsetMinutes, allowedAddress);
        return device;
    }

    public bool IsActive => Status == TimeClockDeviceStatus.Active;

    /// <summary>Cổng TCP mặc định của máy ZKTeco.</summary>
    public const int DefaultPort = 4370;

    /// <summary>Chốt 2026-11-23: EMS kết nối máy qua IP tĩnh cài trên máy và tải lượt (Pull).</summary>
    public bool IsPull => ConnectionMode == TimeClockDeviceConnectionMode.Pull;

    public int EffectivePort => Port ?? DefaultPort;

    /// <summary>
    /// Cách kết nối. Pull bắt buộc IP tĩnh (IPv4/IPv6) của máy – IP cài trên máy, EMS chỉ lưu để kết nối; cổng 1–65535 (trống = 4370);
    /// mật khẩu kết nối (Comm Key) 0–999999 như máy cho phép.
    /// </summary>
    public void SetConnection(TimeClockDeviceConnectionMode mode, string? ipAddress, int? port, int? commKey)
    {
        var ip = string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress.Trim();
        Guard.Against(ip is not null && (ip.Length > 64 || !IPAddress.TryParse(ip, out _)), TimeClockErrors.IpAddressInvalid);
        Guard.Against(mode == TimeClockDeviceConnectionMode.Pull && ip is null, TimeClockErrors.IpAddressRequired);
        Guard.Against(port is < 1 or > 65535, TimeClockErrors.PortInvalid);
        Guard.Against(commKey is < 0 or > 999999, TimeClockErrors.CommKeyInvalid);
        ConnectionMode = mode;
        NetworkAddress = ip;
        Port = port;
        CommKey = commKey;
        EnsurePushRestricted();
    }

    /// <summary>
    /// Chốt bảo mật 2026-12-06: máy tự đẩy (ADMS) gửi lượt qua địa chỉ không đăng nhập, chỉ nhận diện bằng số serial in trên máy → bắt buộc khai
    /// IP/dải được phép, không thì ai biết serial cũng đẩy được lượt chấm giả vào công/lương. Máy EMS kết nối qua IP (Pull) không nhận dữ liệu đẩy.
    /// </summary>
    private void EnsurePushRestricted() =>
        Guard.Against(ConnectionMode == TimeClockDeviceConnectionMode.Push && IsActive && AllowedAddress is null, TimeClockErrors.AllowedAddressRequired);

    /// <summary>Tải lượt thành công: máy đang liên lạc được (dùng chung ngưỡng "mất kết nối" với máy tự đẩy).</summary>
    public void SyncSucceeded(DateTimeOffset at, string? info)
    {
        LastSyncAt = at;
        LastSyncError = null;
        Seen(at, NetworkAddress, info);
    }

    public void SyncFailed(string error) => LastSyncError = string.IsNullOrWhiteSpace(error) ? "Lỗi không xác định" : error.Length > 500 ? error[..500] : error;

    public void Update(string name, Guid? departmentId, int timeZoneOffsetMinutes, string? allowedAddress)
    {
        Guard.Against(timeZoneOffsetMinutes is < -720 or > 840, TimeClockErrors.TimeZoneInvalid);
        Guard.Against(allowedAddress is not null && !AddressRule.TryParse(allowedAddress, out _), TimeClockErrors.AddressInvalid);
        Name = Guard.Required(name, "name", 200);
        DepartmentId = departmentId;
        TimeZoneOffsetMinutes = timeZoneOffsetMinutes;
        AllowedAddress = Guard.Optional(allowedAddress, "allowedAddress", 100)?.Trim();
    }

    public void SetActive(bool active)
    {
        Status = active ? TimeClockDeviceStatus.Active : TimeClockDeviceStatus.Inactive;
        EnsurePushRestricted();
    }

    /// <summary>Địa chỉ nguồn có được phép gửi không. Chưa khai địa chỉ được phép = từ chối (chốt bảo mật 2026-12-06; trước đây là nhận mọi địa chỉ).</summary>
    public bool Accepts(IPAddress? remote) =>
        AllowedAddress is not null && remote is not null && AddressRule.TryParse(AllowedAddress, out var rule) && rule.Contains(remote);

    public void Seen(DateTimeOffset at, string? address, string? info)
    {
        LastSeenAt = at;
        LastAddress = address is null ? null : Guard.Optional(address, "address", 64);
        if (!string.IsNullOrWhiteSpace(info)) Info = info.Length > 500 ? info[..500] : info;
    }

    /// <summary>Giờ đồng hồ máy (không múi giờ) → thời điểm tuyệt đối theo múi giờ khai báo của máy (NFR-TIME-001: không theo giờ máy chủ).</summary>
    public DateTimeOffset ToInstant(DateTime local) =>
        new(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeSpan.FromMinutes(TimeZoneOffsetMinutes));
}

/// <summary>Nhật ký một lần máy đẩy lượt: nguyên văn dữ liệu + kết quả; cập nhật lại khi xử lý lại (sau khi bổ sung mã chấm công).</summary>
public sealed partial class TimeClockBatch
{
    public static TimeClockBatch Create(Guid companyId, Guid deviceId, DateTimeOffset receivedAt, string payload) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            TimeClockDeviceId = Guard.Required(deviceId, "deviceId"),
            ReceivedAt = receivedAt,
            Payload = payload ?? string.Empty,
        };

    /// <summary>Xử lý lại: lượt đã tạo ở lần trước nay thành "trùng" – vẫn tính là tạo bởi lô này, không tính trùng.</summary>
    public void Record(int lines, int created, int duplicates, IReadOnlyList<string> errors)
    {
        var createdBefore = CreatedCount;
        LineCount = lines;
        CreatedCount = createdBefore + created;
        DuplicateCount = Math.Max(0, duplicates - createdBefore);
        ErrorCount = errors.Count;
        ErrorDetail = errors.Count == 0 ? null : string.Join('\n', errors);
    }
}

/// <summary>Mã chấm công (PIN) của nhân viên trên máy; một PIN đang dùng chỉ thuộc một nhân viên.</summary>
public sealed partial class TimeClockEnrollment
{
    public static TimeClockEnrollment Create(Guid companyId, Guid employeeId, string pin) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            PIN = Guard.Required(pin, "pin", 50).Trim(),
            Status = TimeClockEnrollmentStatus.Active,
        };

    public bool IsActive => Status == TimeClockEnrollmentStatus.Active;

    public void Revoke()
    {
        Guard.Against(!IsActive, TimeClockErrors.EnrollmentRevoked);
        Status = TimeClockEnrollmentStatus.Revoked;
    }
}

/// <summary>Một dòng ATTLOG của máy ZKTeco: PIN \t yyyy-MM-dd HH:mm:ss \t trạng thái \t kiểu xác thực \t ...</summary>
public sealed record ZkAttendanceLine(int LineNumber, string Pin, DateTime LocalTime, string? Status, string? Verify, string Raw)
{
    /// <summary>Đọc nội dung bảng ATTLOG; dòng trống bỏ qua, dòng sai định dạng trả lỗi kèm số dòng.</summary>
    public static (IReadOnlyList<ZkAttendanceLine> Lines, IReadOnlyList<string> Errors) Parse(string payload)
    {
        var lines = new List<ZkAttendanceLine>();
        var errors = new List<string>();
        var number = 0;
        foreach (var raw in (payload ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
        {
            number++;
            var text = raw.Trim();
            if (text.Length == 0) continue;
            var parts = text.Split('\t');
            if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0])
                || !DateTime.TryParseExact(parts[1].Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            {
                errors.Add($"Dòng {number}: không đúng định dạng ATTLOG ({Truncate(text)}).");
                continue;
            }
            lines.Add(new ZkAttendanceLine(number, parts[0].Trim(), at, parts.ElementAtOrDefault(2)?.Trim(), parts.ElementAtOrDefault(3)?.Trim(), text));
        }
        return (lines, errors);
    }

    /// <summary>Mã sự kiện nguồn: máy ZKTeco không có mã lượt riêng – (PIN, thời điểm) là duy nhất trên một máy.</summary>
    public string SourceEventId => $"{Pin}|{LocalTime:yyyyMMddHHmmss}";

    private static string Truncate(string text) => text.Length > 80 ? text[..80] + "…" : text;
}

/// <summary>Một IP hoặc dải CIDR (IPv4/IPv6).</summary>
public sealed record AddressRule(IPAddress Network, int PrefixLength)
{
    public static bool TryParse(string? text, out AddressRule rule)
    {
        rule = null!;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split('/');
        if (!IPAddress.TryParse(parts[0], out var ip)) return false;
        var max = ip.GetAddressBytes().Length * 8;
        var prefix = max;
        if (parts.Length == 2 && (!int.TryParse(parts[1], out prefix) || prefix < 0 || prefix > max)) return false;
        if (parts.Length > 2) return false;
        rule = new AddressRule(ip, prefix);
        return true;
    }

    public bool Contains(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        // Cùng máy chủ: 127.0.0.1 và ::1 là một (localhost có thể phân giải ra IPv6).
        if (IPAddress.IsLoopback(address) && IPAddress.IsLoopback(Network) && PrefixLength == Network.GetAddressBytes().Length * 8) return true;
        var a = Network.GetAddressBytes();
        var b = address.GetAddressBytes();
        if (a.Length != b.Length) return false;
        var bits = PrefixLength;
        for (var i = 0; i < a.Length && bits > 0; i++, bits -= 8)
        {
            var mask = bits >= 8 ? (byte)0xFF : (byte)(0xFF << (8 - bits));
            if ((a[i] & mask) != (b[i] & mask)) return false;
        }
        return true;
    }
}

public static class TimeClockErrors
{
    public static readonly Error TimeZoneInvalid = Error.Validation("timeZoneOffsetMinutes", "Múi giờ trong khoảng −720 đến +840 phút (VN = 420).");

    public static readonly Error AddressInvalid = Error.Validation("allowedAddress", "Địa chỉ được phép là một IP hoặc dải CIDR, vd 192.168.1.0/24.");
    public static readonly Error AllowedAddressRequired = Error.Validation("allowedAddress",
        "Máy tự đẩy (ADMS) phải khai IP hoặc dải IP được phép gửi dữ liệu – chống lượt chấm công giả.");

    public static readonly Error IpAddressRequired = Error.Validation("ipAddress", "Kết nối qua IP cần địa chỉ IP tĩnh đã cài trên máy chấm công.");

    public static readonly Error IpAddressInvalid = Error.Validation("ipAddress", "Địa chỉ IP không hợp lệ (vd 192.168.1.201).");

    public static readonly Error PortInvalid = Error.Validation("port", "Cổng trong khoảng 1–65535 (máy ZKTeco mặc định 4370).");

    public static readonly Error CommKeyInvalid = Error.Validation("commKey", "Mật khẩu kết nối là số 0–999999 như cài trên máy.");

    public static readonly Error NotPullDevice = Error.Conflict("TIME_CLOCK_NOT_PULL", "Máy này tự đẩy dữ liệu (ADMS) – EMS không chủ động tải lượt.");

    public static readonly Error DeviceInactive = Error.Conflict("TIME_CLOCK_INACTIVE", "Máy đang ngừng dùng.");

    public static readonly Error SerialMismatch = Error.Conflict("TIME_CLOCK_SERIAL_MISMATCH",
        "Máy ở địa chỉ IP này có số serial khác với máy đã đăng ký – kiểm tra IP cài trên máy.");

    public static Error Unreachable(string detail) => Error.Conflict("TIME_CLOCK_UNREACHABLE", Texts.F("Không kết nối được máy chấm công: {0}", detail));

    public static readonly Error SerialExists =Error.Conflict("TIME_CLOCK_SERIAL_EXISTS", "Số serial máy đã được đăng ký.");

    public static readonly Error PinExists = Error.Conflict("TIME_CLOCK_PIN_EXISTS", "Mã chấm công này đang gắn với nhân viên khác.");

    public static readonly Error EmployeeHasPin = Error.Conflict("TIME_CLOCK_EMPLOYEE_HAS_PIN", "Nhân viên đã có mã chấm công đang dùng.");

    public static readonly Error EnrollmentRevoked = Error.Conflict("TIME_CLOCK_ENROLLMENT_REVOKED", "Mã chấm công đã thu hồi.");
}
