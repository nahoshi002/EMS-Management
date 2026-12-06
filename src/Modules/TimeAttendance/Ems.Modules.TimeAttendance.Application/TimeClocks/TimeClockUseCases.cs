using System.Net;
using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application.TimeClocks;

// NV-05, FR-TIME-002 (UAT-026), thiết kế M07 "kết nối máy chấm công", NAH "mỗi đầu nối có nhật ký, trạng thái đồng bộ và cơ chế đối soát" –
// chốt 2026-11-14: máy ZKTeco trong LAN tự đẩy lượt (ADMS/iClock) về EMS; lượt đi qua RawIngestion (chống trùng theo nguồn + mã sự kiện).

/// <summary>Cấu hình mục "Attendance:TimeClock".</summary>
public sealed class TimeClockOptions
{
    /// <summary>Không liên lạc quá số phút này = mất kết nối.</summary>
    public int OfflineAfterMinutes { get; set; } = 30;

    public bool MonitorEnabled { get; set; } = true;

    public int MonitorIntervalMinutes { get; set; } = 10;

    /// <summary>Mã vai trò nhận cảnh báo máy mất kết nối (trống = không cảnh báo).</summary>
    public string? AlertRoleCode { get; set; }

    /// <summary>
    /// Lấy IP máy từ X-Forwarded-For (giá trị cuối) – CHỈ bật khi API chỉ nhận yêu cầu qua reverse proxy tin cậy (compose production: nginx đặt header).
    /// </summary>
    public bool TrustForwardedFor { get; set; }

    /// <summary>Worker tải lượt từ máy kết nối qua IP (chốt 2026-11-23).</summary>
    public bool PullEnabled { get; set; } = true;

    public int PullIntervalMinutes { get; set; } = 5;

    public int ConnectTimeoutSeconds { get; set; } = 5;

    /// <summary>Thời gian chờ mỗi lần đọc dữ liệu từ máy (máy nhiều lượt đọc lâu).</summary>
    public int ReadTimeoutSeconds { get; set; } = 60;

    /// <summary>Lần tải đầu tiên của một máy: chỉ lấy lượt trong số ngày gần nhất.</summary>
    public int InitialPullDays { get; set; } = 62;

    /// <summary>Các lần sau: lấy lượt từ lần tải thành công trừ số giờ này (lượt chấm muộn, lệch đồng hồ) – lượt đã nhận được bỏ qua.</summary>
    public int PullLookbackHours { get; set; } = 48;
}

[RequirePermission(TimePermissions.TimeClockRead)]
public sealed record ListTimeClockDevicesQuery : IQuery<IReadOnlyList<TimeClockDeviceViewDto>>;

/// <summary>
/// Khai báo máy. <paramref name="ConnectionMode"/> trống = Pull (chốt 2026-11-23: EMS kết nối máy qua IP tĩnh); Pull mà bỏ trống số serial thì EMS kết
/// nối máy để đọc. Push = máy tự đẩy ADMS (số serial bắt buộc).
/// </summary>
[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record CreateTimeClockDeviceCommand(string? SerialNumber, string Name, Guid? DepartmentId, int? TimeZoneOffsetMinutes, string? AllowedAddress,
    TimeClockDeviceConnectionMode? ConnectionMode = null, string? NetworkAddress = null, int? Port = null, int? CommKey = null)
    : ICommand<TimeClockDeviceViewDto>
{
    /// <summary>Không ghi cách kết nối: có IP = Pull, không có IP = Push (giữ tương thích lời gọi trước 2026-11-23).</summary>
    public TimeClockDeviceConnectionMode Mode =>
        ConnectionMode ?? (string.IsNullOrWhiteSpace(NetworkAddress) ? TimeClockDeviceConnectionMode.Push : TimeClockDeviceConnectionMode.Pull);
}

/// <summary>Sửa máy (không đổi số serial). <paramref name="ConnectionMode"/> trống = giữ; <paramref name="CommKey"/> trống = giữ, ClearCommKey = bỏ.</summary>
[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record UpdateTimeClockDeviceCommand(Guid Id, byte[] RowVersion, string Name, Guid? DepartmentId, int? TimeZoneOffsetMinutes,
    string? AllowedAddress, TimeClockDeviceConnectionMode? ConnectionMode = null, string? NetworkAddress = null, int? Port = null, int? CommKey = null,
    bool ClearCommKey = false) : ICommand<TimeClockDeviceViewDto>;

[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record SetTimeClockDeviceActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<TimeClockDeviceViewDto>;

/// <summary>Nhật ký đồng bộ (mới nhất trước, tối đa 200 lô); <paramref name="ErrorsOnly"/> = chỉ lô có dòng lỗi.</summary>
[RequirePermission(TimePermissions.TimeClockRead)]
public sealed record ListTimeClockBatchesQuery(Guid DeviceId, bool ErrorsOnly) : IQuery<IReadOnlyList<TimeClockBatchDto>>;

/// <summary>Xử lý lại lô (vd sau khi bổ sung mã chấm công): lượt đã nhận báo trùng, không tạo thêm.</summary>
[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record ReprocessTimeClockBatchCommand(Guid Id) : ICommand<TimeClockBatchDto>;

[RequirePermission(TimePermissions.TimeClockRead)]
public sealed record ListTimeClockEnrollmentsQuery(Guid? EmployeeId) : IQuery<IReadOnlyList<TimeClockEnrollmentViewDto>>;

[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record CreateTimeClockEnrollmentCommand(Guid EmployeeId, string Pin) : ICommand<TimeClockEnrollmentViewDto>;

[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record RevokeTimeClockEnrollmentCommand(Guid Id, byte[] RowVersion) : ICommand<TimeClockEnrollmentViewDto>;

internal sealed class SaveDeviceValidator : AbstractValidator<CreateTimeClockDeviceCommand>
{
    public SaveDeviceValidator()
    {
        RuleFor(x => x.SerialNumber).RequiredText(50).When(x => x.Mode == TimeClockDeviceConnectionMode.Push);
        RuleFor(x => x.SerialNumber).MaximumLength(50).Matches("^[A-Za-z0-9_-]+$").WithMessage(_ => Texts.T("Số serial chỉ gồm chữ, số, '-' và '_'."))
            .When(x => !string.IsNullOrWhiteSpace(x.SerialNumber));
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class UpdateDeviceValidator : AbstractValidator<UpdateTimeClockDeviceCommand>
{
    public UpdateDeviceValidator() => RuleFor(x => x.Name).RequiredText(200);
}

internal sealed class EnrollmentValidator : AbstractValidator<CreateTimeClockEnrollmentCommand>
{
    public EnrollmentValidator()
    {
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.Pin).RequiredText(50);
    }
}

internal sealed class TimeClockHandlers(
    ITimeDbContext db,
    ICurrentUser currentUser,
    IHumanResourceModuleApi humanResource,
    TimeClockReceiver receiver,
    ITimeClockConnector connector,
    IOptions<TimeOptions> options,
    TimeProvider clock) :
    IQueryHandler<ListTimeClockDevicesQuery, IReadOnlyList<TimeClockDeviceViewDto>>,
    ICommandHandler<CreateTimeClockDeviceCommand, TimeClockDeviceViewDto>,
    ICommandHandler<UpdateTimeClockDeviceCommand, TimeClockDeviceViewDto>,
    ICommandHandler<SetTimeClockDeviceActiveCommand, TimeClockDeviceViewDto>,
    IQueryHandler<ListTimeClockBatchesQuery, IReadOnlyList<TimeClockBatchDto>>,
    ICommandHandler<ReprocessTimeClockBatchCommand, TimeClockBatchDto>,
    IQueryHandler<ListTimeClockEnrollmentsQuery, IReadOnlyList<TimeClockEnrollmentViewDto>>,
    ICommandHandler<CreateTimeClockEnrollmentCommand, TimeClockEnrollmentViewDto>,
    ICommandHandler<RevokeTimeClockEnrollmentCommand, TimeClockEnrollmentViewDto>
{
    private const int DefaultOffset = 420;

    public async Task<Result<IReadOnlyList<TimeClockDeviceViewDto>>> Handle(ListTimeClockDevicesQuery query, CancellationToken cancellationToken)
    {
        var devices = await db.TimeClockDevices.AsNoTracking().OrderBy(d => d.Name).ToListAsync(cancellationToken);
        var views = new List<TimeClockDeviceViewDto>();
        foreach (var d in devices) views.Add(await ViewAsync(d, cancellationToken));
        return views;
    }

    public async Task<Result<TimeClockDeviceViewDto>> Handle(CreateTimeClockDeviceCommand command, CancellationToken cancellationToken)
    {
        var mode = command.Mode;
        var serial = command.SerialNumber?.Trim();
        if (string.IsNullOrEmpty(serial))
        {
            // Pull: EMS kết nối IP tĩnh cài trên máy để đọc số serial (chốt 2026-11-23).
            if (string.IsNullOrWhiteSpace(command.NetworkAddress) || !IPAddress.TryParse(command.NetworkAddress.Trim(), out _))
                return TimeClockErrors.IpAddressRequired;
            try
            {
                serial = (await connector.ProbeAsync(command.NetworkAddress.Trim(), command.Port ?? TimeClockDevice.DefaultPort, command.CommKey,
                    cancellationToken)).SerialNumber;
            }
            catch (TimeClockConnectionException ex)
            {
                return TimeClockErrors.Unreachable(ex.Message);
            }
        }
        // Số serial phải duy nhất trên toàn hệ thống (máy tự đẩy không gửi mã công ty).
        if (await db.TimeClockDevices.IgnoreQueryFilters().AnyAsync(d => d.SerialNumber == serial, cancellationToken)) return TimeClockErrors.SerialExists;
        var device = TimeClockDevice.Create(currentUser.CompanyId, serial, command.Name, command.DepartmentId, command.TimeZoneOffsetMinutes ?? DefaultOffset,
            Normalize(command.AllowedAddress));
        device.SetConnection(mode, command.NetworkAddress, command.Port, command.CommKey);
        db.TimeClockDevices.Add(device);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(device, cancellationToken);
    }

    public async Task<Result<TimeClockDeviceViewDto>> Handle(UpdateTimeClockDeviceCommand command, CancellationToken cancellationToken)
    {
        var device = await db.TimeClockDevices.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (device is null) return CommonErrors.NotFound(nameof(TimeClockDevice));
        var version = db.CheckAndTrackVersion(device, command.RowVersion);
        if (version.IsFailure) return version.Error;
        device.Update(command.Name, command.DepartmentId, command.TimeZoneOffsetMinutes ?? device.TimeZoneOffsetMinutes, Normalize(command.AllowedAddress));
        var mode = command.ConnectionMode ?? device.ConnectionMode;
        device.SetConnection(mode, command.ConnectionMode is null && command.NetworkAddress is null ? device.NetworkAddress : command.NetworkAddress,
            command.ConnectionMode is null && command.NetworkAddress is null ? device.Port : command.Port,
            command.ClearCommKey ? null : command.CommKey ?? device.CommKey);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(device, cancellationToken);
    }

    public async Task<Result<TimeClockDeviceViewDto>> Handle(SetTimeClockDeviceActiveCommand command, CancellationToken cancellationToken)
    {
        var device = await db.TimeClockDevices.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (device is null) return CommonErrors.NotFound(nameof(TimeClockDevice));
        var version = db.CheckAndTrackVersion(device, command.RowVersion);
        if (version.IsFailure) return version.Error;
        device.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(device, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<TimeClockBatchDto>>> Handle(ListTimeClockBatchesQuery query, CancellationToken cancellationToken) =>
        await db.TimeClockBatches.AsNoTracking().Where(b => b.TimeClockDeviceId == query.DeviceId)
            .Where(b => !query.ErrorsOnly || b.ErrorCount > 0)
            .OrderByDescending(b => b.ReceivedAt).Take(200).Select(TimeClockBatchMappings.Projection).ToListAsync(cancellationToken);

    public async Task<Result<TimeClockBatchDto>> Handle(ReprocessTimeClockBatchCommand command, CancellationToken cancellationToken)
    {
        var batch = await db.TimeClockBatches.FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        var device = batch is null ? null : await db.TimeClockDevices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == batch.TimeClockDeviceId, cancellationToken);
        if (batch is null || device is null) return CommonErrors.NotFound(nameof(TimeClockBatch));
        await receiver.ProcessAsync(device, batch, cancellationToken);
        db.RecordAccess("Time_Clock_Batch", batch.Id, "Reprocess", new { batch.CreatedCount, batch.ErrorCount });
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }

    public async Task<Result<IReadOnlyList<TimeClockEnrollmentViewDto>>> Handle(ListTimeClockEnrollmentsQuery query, CancellationToken cancellationToken)
    {
        var items = await db.TimeClockEnrollments.AsNoTracking().Where(e => query.EmployeeId == null || e.EmployeeId == query.EmployeeId)
            .OrderBy(e => e.PIN).Take(2000).ToListAsync(cancellationToken);
        var people = await PeopleAsync(items.Select(e => e.EmployeeId), cancellationToken);
        return items.Select(e => View(e, people)).ToList();
    }

    public async Task<Result<TimeClockEnrollmentViewDto>> Handle(CreateTimeClockEnrollmentCommand command, CancellationToken cancellationToken)
    {
        if (!await humanResource.EmployeeExistsAsync(command.EmployeeId, cancellationToken)) return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        var pin = command.Pin.Trim();
        if (await db.TimeClockEnrollments.AnyAsync(e => e.PIN == pin && e.Status == TimeClockEnrollmentStatus.Active, cancellationToken))
            return TimeClockErrors.PinExists;
        if (await db.TimeClockEnrollments.AnyAsync(e => e.EmployeeId == command.EmployeeId && e.Status == TimeClockEnrollmentStatus.Active, cancellationToken))
            return TimeClockErrors.EmployeeHasPin;
        var enrollment = TimeClockEnrollment.Create(currentUser.CompanyId, command.EmployeeId, pin);
        db.TimeClockEnrollments.Add(enrollment);
        await db.SaveChangesAsync(cancellationToken);
        return View(enrollment, await PeopleAsync([enrollment.EmployeeId], cancellationToken));
    }

    public async Task<Result<TimeClockEnrollmentViewDto>> Handle(RevokeTimeClockEnrollmentCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await db.TimeClockEnrollments.FirstOrDefaultAsync(e => e.Id == command.Id, cancellationToken);
        if (enrollment is null) return CommonErrors.NotFound(nameof(TimeClockEnrollment));
        var version = db.CheckAndTrackVersion(enrollment, command.RowVersion);
        if (version.IsFailure) return version.Error;
        enrollment.Revoke();
        await db.SaveChangesAsync(cancellationToken);
        return View(enrollment, await PeopleAsync([enrollment.EmployeeId], cancellationToken));
    }

    private static string? Normalize(string? address) => string.IsNullOrWhiteSpace(address) ? null : address.Trim();

    private async Task<TimeClockDeviceViewDto> ViewAsync(TimeClockDevice device, CancellationToken cancellationToken)
    {
        var last = await db.TimeClockBatches.AsNoTracking().Where(b => b.TimeClockDeviceId == device.Id).MaxAsync(b => (DateTimeOffset?)b.ReceivedAt, cancellationToken);
        var errors = await db.TimeClockBatches.AsNoTracking().CountAsync(b => b.TimeClockDeviceId == device.Id && b.ErrorCount > 0, cancellationToken);
        // Mật khẩu kết nối không trả về API.
        return new TimeClockDeviceViewDto(device.ToDto() with { CommKey = null }, TimeClockStatus.IsOnline(device, clock.GetUtcNow(), options.Value.TimeClock),
            last, errors, device.CommKey is not null);
    }

    private async Task<IReadOnlyDictionary<Guid, EmployeeContact>> PeopleAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken) =>
        (await humanResource.GetEmployeeContactsAsync(ids.Distinct().ToList(), clock.GetLocalToday(), cancellationToken)).ToDictionary(c => c.EmployeeId);

    private static TimeClockEnrollmentViewDto View(TimeClockEnrollment e, IReadOnlyDictionary<Guid, EmployeeContact> people) =>
        new(e.ToDto(), people.GetValueOrDefault(e.EmployeeId)?.Code ?? "", people.GetValueOrDefault(e.EmployeeId)?.Name ?? "");
}

public static class TimeClockStatus
{
    public static bool IsOnline(TimeClockDevice device, DateTimeOffset now, TimeClockOptions options) =>
        device.IsActive && device.LastSeenAt is { } seen && now - seen <= TimeSpan.FromMinutes(Math.Max(1, options.OfflineAfterMinutes));
}

/// <summary>Máy đã nhận diện (trước khi biết công ty của phiên).</summary>
public sealed record TimeClockIdentity(Guid DeviceId, Guid CompanyId, bool Active, bool AddressAllowed);

/// <summary>
/// Nhận dữ liệu máy chấm công (giao thức ZKTeco ADMS/iClock): tra máy theo số serial (không theo công ty), ghi nhận lần liên lạc, lưu nguyên văn lô ATTLOG
/// rồi chuyển lượt cho <see cref="RawIngestion"/> (PIN → nhân viên qua mã chấm công, không có thì PIN = mã nhân viên). Tầng Web đặt phiên công ty của máy
/// trước khi gọi các hàm ghi.
/// </summary>
public sealed class TimeClockReceiver
{
    private readonly ITimeDbContext _db;
    private readonly IHumanResourceModuleApi _humanResource;
    private readonly TimeProvider _clock;
    private readonly ILogger<TimeClockReceiver> _logger;
    private readonly IServiceProvider _services;

    public TimeClockReceiver(ITimeDbContext db, IHumanResourceModuleApi humanResource, TimeProvider clock, ILogger<TimeClockReceiver> logger,
        IServiceProvider services)
    {
        _db = db;
        _humanResource = humanResource;
        _clock = clock;
        _logger = logger;
        _services = services;
    }

    public async Task<TimeClockIdentity?> IdentifyAsync(string? serialNumber, IPAddress? remote, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(serialNumber)) return null;
        var serial = serialNumber.Trim();
        var device = await _db.TimeClockDevices.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(d => d.SerialNumber == serial, cancellationToken);
        if (device is null)
        {
            _logger.LogWarning("Máy chấm công chưa đăng ký gửi dữ liệu: SN={Serial}, IP={Address}", serial, remote);
            return null;
        }
        var allowed = device.Accepts(remote);
        // Cảnh báo (chốt bảo mật 2026-12-06): serial đã đăng ký nhưng gửi từ địa chỉ không được phép, hoặc máy tự đẩy chưa khai địa chỉ – lượt bị từ chối.
        if (!allowed)
            _logger.LogWarning("Máy chấm công SN={Serial} gửi dữ liệu từ địa chỉ không được phép {Address} (được phép: {Allowed}) – đã từ chối.",
                serial, remote, device.AllowedAddress ?? "(chưa khai)");
        return new TimeClockIdentity(device.Id, device.CompanyId, device.IsActive, allowed);
    }

    /// <summary>Ghi nhận lần liên lạc (gọi trong phiên công ty của máy).</summary>
    public async Task TouchAsync(Guid deviceId, IPAddress? remote, string? info, CancellationToken cancellationToken)
    {
        var device = await _db.TimeClockDevices.FirstAsync(d => d.Id == deviceId, cancellationToken);
        device.Seen(_clock.GetUtcNow(), remote?.ToString(), info);
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Nhận bảng ATTLOG: lưu lô nguyên văn và xử lý; trả số dòng lượt đã đọc (máy cần "OK: n").</summary>
    public async Task<int> ReceiveAttendanceAsync(Guid deviceId, string payload, IPAddress? remote, CancellationToken cancellationToken)
    {
        var device = await _db.TimeClockDevices.FirstAsync(d => d.Id == deviceId, cancellationToken);
        var now = _clock.GetUtcNow();
        device.Seen(now, remote?.ToString(), null);
        var batch = TimeClockBatch.Create(device.CompanyId, device.Id, now, payload);
        _db.TimeClockBatches.Add(batch);
        var lines = await ProcessAsync(device, batch, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return lines;
    }

    /// <summary>Đọc lô, tra PIN, nhận lượt qua RawIngestion (chống trùng); cập nhật kết quả của lô (chưa lưu).</summary>
    internal async Task<int> ProcessAsync(TimeClockDevice device, TimeClockBatch batch, CancellationToken cancellationToken)
    {
        var (lines, parseErrors) = ZkAttendanceLine.Parse(batch.Payload);
        var pins = lines.Select(l => l.Pin).Distinct().ToList();
        var enrolled = await _db.TimeClockEnrollments.AsNoTracking().Where(e => pins.Contains(e.PIN) && e.Status == TimeClockEnrollmentStatus.Active)
            .ToDictionaryAsync(e => e.PIN, e => e.EmployeeId, cancellationToken);
        var source = $"ZK:{device.SerialNumber}";
        var punches = lines.Select((l, i) => new RawPunch(i, l.Pin, source, l.SourceEventId, device.ToInstant(l.LocalTime),
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(l.Raw))), enrolled.TryGetValue(l.Pin, out var id) ? id : null)).ToList();

        var ingestion = (RawIngestion)_services.GetService(typeof(RawIngestion))!;
        IReadOnlyList<RawIngestion.Outcome> outcomes = punches.Count == 0 ? Array.Empty<RawIngestion.Outcome>()
            : await ingestion.CheckAndAddAsync(punches, write: true, cancellationToken);
        var errors = parseErrors.Concat(outcomes.Where(o => o.Kind is "Error" or "Conflict")
            .Select(o => $"Dòng {lines[o.Index].LineNumber} (PIN {lines[o.Index].Pin}): {(o.Kind == "Conflict" ? "xung đột với lượt đã nhận" : o.Message)}")).ToList();
        batch.Record(lines.Count + parseErrors.Count, outcomes.Count(o => o.Kind == "Created"), outcomes.Count(o => o.Kind == "Duplicate"), errors);
        return lines.Count + parseErrors.Count;
    }
}

/// <summary>Worker: cảnh báo máy đang dùng mất kết nối quá ngưỡng cho vai trò cấu hình (mỗi máy tối đa một lần mỗi ngày).</summary>
public sealed class TimeClockMonitor(ITimeDbContext db, ISecurityModuleApi security, INotificationPublisher notifications, IOptions<TimeOptions> options,
    TimeProvider clock)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value.TimeClock;
        if (string.IsNullOrWhiteSpace(settings.AlertRoleCode)) return 0;
        var now = clock.GetUtcNow();
        var devices = await db.TimeClockDevices.AsNoTracking().Where(d => d.Status == TimeClockDeviceStatus.Active).ToListAsync(cancellationToken);
        var offline = devices.Where(d => !TimeClockStatus.IsOnline(d, now, settings)).ToList();
        if (offline.Count == 0) return 0;
        var users = await security.GetActiveUserIdsInRoleAsync(settings.AlertRoleCode, now, cancellationToken);
        if (users.Count == 0) return 0;
        var sent = 0;
        foreach (var d in offline)
            sent += await notifications.PublishAsync(NotificationRequest.Localized(users.ToList(), "Time_Clock_Device", d.Id,
                () => d.LastSeenAt is { } s
                    ? Texts.F("Máy chấm công {0} ({1}) mất kết nối từ {2:dd/MM HH:mm}", d.Name, d.SerialNumber, TimeZoneInfo.ConvertTime(s, EmsTime.Vietnam))
                    : Texts.F("Máy chấm công {0} ({1}) mất kết nối (chưa từng liên lạc)", d.Name, d.SerialNumber),
                $"TimeClock_Offline:{d.Id:N}:{EmsTime.ToLocalDate(now):yyyyMMdd}"), cancellationToken);
        return sent;
    }
}

/// <summary>Máy chấm công làm nguồn thông báo (cảnh báo mất kết nối): mở được khi có quyền xem máy chấm công.</summary>
internal sealed class TimeClockResourceAccess(ITimeDbContext db, IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => "Time_Clock_Device";

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.TimeClockDevices.AnyAsync(d => d.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(TimePermissions.TimeClockRead, cancellationToken) && await ExistsAsync(resourceId, cancellationToken);
}
