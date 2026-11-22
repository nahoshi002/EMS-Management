using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application.TimeClocks;

// Chốt 2026-11-23 (người dùng): dữ liệu chấm công chủ yếu lấy từ máy chấm công qua IP; lượt từ máy mặc định hợp lệ. EMS tìm/kết nối máy qua IP tĩnh
// cài sẵn trên máy; thông tin khác của máy (tên, nơi đặt, múi giờ…) khai báo trên EMS. Giao thức TCP của ZKTeco (cổng 4370) ở tầng Infrastructure.

/// <summary>Thông tin máy đọc được khi kết nối.</summary>
public sealed record TimeClockProbe(string SerialNumber, string? DeviceName, string? Platform, string? Firmware, DateTime? DeviceTime, int Users, int Records);

/// <summary>Một lượt chấm công trên máy: mã người trên máy (PIN), giờ đồng hồ máy (không múi giờ), trạng thái và kiểu xác thực.</summary>
public sealed record TimeClockLog(string Pin, DateTime LocalTime, int Status, int Punch);

/// <summary>Không kết nối/đọc được máy (mất mạng, sai IP/cổng, sai mật khẩu kết nối, máy trả lỗi).</summary>
public sealed class TimeClockConnectionException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Kết nối máy chấm công qua mạng (cài đặt: giao thức TCP ZKTeco).</summary>
public interface ITimeClockConnector
{
    Task<TimeClockProbe> ProbeAsync(string address, int port, int? commKey, CancellationToken cancellationToken);

    Task<(TimeClockProbe Probe, IReadOnlyList<TimeClockLog> Logs)> ReadAttendanceAsync(string address, int port, int? commKey, CancellationToken cancellationToken);
}

/// <summary>Tìm máy theo IP tĩnh (chưa đăng ký): đọc số serial, model, giờ máy, số lượt – để khai báo máy trên EMS.</summary>
[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record ProbeTimeClockQuery(string NetworkAddress, int? Port, int? CommKey) : IQuery<TimeClockProbeDto>;

/// <summary>Đồng bộ ngay: tải lượt từ máy kết nối qua IP (Worker cũng tải định kỳ).</summary>
[RequirePermission(TimePermissions.TimeClockManage)]
public sealed record SyncTimeClockCommand(Guid Id) : ICommand<TimeClockSyncResultDto>;

internal sealed class TimeClockPullHandlers(ITimeDbContext db, ITimeClockConnector connector, TimeClockPuller puller) :
    IQueryHandler<ProbeTimeClockQuery, TimeClockProbeDto>,
    ICommandHandler<SyncTimeClockCommand, TimeClockSyncResultDto>
{
    public async Task<Result<TimeClockProbeDto>> Handle(ProbeTimeClockQuery query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query.NetworkAddress) || !System.Net.IPAddress.TryParse(query.NetworkAddress.Trim(), out _))
            return TimeClockErrors.IpAddressInvalid;
        if (query.Port is < 1 or > 65535) return TimeClockErrors.PortInvalid;
        TimeClockProbe probe;
        try
        {
            probe = await connector.ProbeAsync(query.NetworkAddress.Trim(), query.Port ?? TimeClockDevice.DefaultPort, query.CommKey, cancellationToken);
        }
        catch (TimeClockConnectionException ex)
        {
            return TimeClockErrors.Unreachable(ex.Message);
        }
        var mine = await db.TimeClockDevices.AsNoTracking().Where(d => d.SerialNumber == probe.SerialNumber).Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var anywhere = mine is null && await db.TimeClockDevices.IgnoreQueryFilters().AnyAsync(d => d.SerialNumber == probe.SerialNumber, cancellationToken);
        return new TimeClockProbeDto(probe.SerialNumber, probe.DeviceName, probe.Platform, probe.Firmware, probe.DeviceTime, probe.Users, probe.Records,
            mine, anywhere);
    }

    public async Task<Result<TimeClockSyncResultDto>> Handle(SyncTimeClockCommand command, CancellationToken cancellationToken)
    {
        var device = await db.TimeClockDevices.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (device is null) return CommonErrors.NotFound(nameof(TimeClockDevice));
        if (!device.IsPull) return TimeClockErrors.NotPullDevice;
        if (!device.IsActive) return TimeClockErrors.DeviceInactive;
        var result = await puller.PullAsync(device, cancellationToken);
        db.RecordAccess("Time_Clock_Device", device.Id, "Sync", new { result.IsSuccess, NewLines = result.IsSuccess ? result.Value.NewLines : 0 });
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }
}

/// <summary>
/// Tải lượt từ một máy kết nối qua IP: đọc toàn bộ nhật ký trên máy, giữ lượt trong cửa sổ (lần đầu: InitialPullDays ngày; sau đó từ lần tải thành công
/// trừ PullLookbackHours), bỏ lượt đã nhận (cùng nguồn "ZK:&lt;serial&gt;" + mã sự kiện như máy tự đẩy), ghi phần mới thành một lô ATTLOG rồi xử lý qua
/// <see cref="TimeClockReceiver"/> (PIN → nhân viên, chống trùng). Không xóa dữ liệu trên máy. Thay đổi chưa lưu – người gọi SaveChanges.
/// </summary>
public sealed class TimeClockPuller(
    ITimeDbContext db,
    ITimeClockConnector connector,
    TimeClockReceiver receiver,
    IOptions<TimeOptions> options,
    TimeProvider clock,
    ILogger<TimeClockPuller> logger)
{
    public async Task<Result<TimeClockSyncResultDto>> PullAsync(TimeClockDevice device, CancellationToken cancellationToken)
    {
        var settings = options.Value.TimeClock;
        var now = clock.GetUtcNow();
        TimeClockProbe probe;
        IReadOnlyList<TimeClockLog> logs;
        try
        {
            (probe, logs) = await connector.ReadAttendanceAsync(device.NetworkAddress!, device.EffectivePort, device.CommKey, cancellationToken);
        }
        catch (TimeClockConnectionException ex)
        {
            logger.LogWarning("Không tải được lượt từ máy {Serial} ({Address}:{Port}): {Error}", device.SerialNumber, device.NetworkAddress, device.EffectivePort,
                ex.Message);
            device.SyncFailed(ex.Message);
            return TimeClockErrors.Unreachable(ex.Message);
        }
        if (!string.Equals(probe.SerialNumber, device.SerialNumber, StringComparison.OrdinalIgnoreCase))
        {
            device.SyncFailed($"{TimeClockErrors.SerialMismatch.Message} (máy trả {probe.SerialNumber}).");
            return TimeClockErrors.SerialMismatch;
        }

        var from = device.LastSyncAt is { } last ? last.AddHours(-Math.Max(1, settings.PullLookbackHours)) : now.AddDays(-Math.Max(1, settings.InitialPullDays));
        var window = logs.Where(l => device.ToInstant(l.LocalTime) >= from)
            .Select(l => new ZkAttendanceLine(0, l.Pin, l.LocalTime, l.Status.ToString(), l.Punch.ToString(), ""))
            .DistinctBy(l => l.SourceEventId).ToList();
        var source = $"ZK:{device.SerialNumber}";
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chunk in window.Select(l => l.SourceEventId).Chunk(500))
            known.UnionWith(await db.AttendanceRaws.AsNoTracking().Where(r => r.Source == source && chunk.Contains(r.SourceEventId))
                .Select(r => r.SourceEventId).ToListAsync(cancellationToken));
        var fresh = window.Where(l => !known.Contains(l.SourceEventId)).OrderBy(l => l.LocalTime).ToList();

        var info = string.Join(" · ", new[] { probe.DeviceName, probe.Platform, probe.Firmware }.Where(s => !string.IsNullOrWhiteSpace(s)));
        device.SyncSucceeded(now, string.IsNullOrEmpty(info) ? null : $"{info} · {probe.Records} lượt trên máy");
        if (fresh.Count == 0) return new TimeClockSyncResultDto(device.Id, probe.Records, 0, 0, 0, 0, null, now);

        // Lô lưu nguyên văn theo định dạng ATTLOG (như máy tự đẩy) để xử lý lại được sau khi bổ sung mã chấm công.
        var payload = string.Join('\n', fresh.Select(l => $"{l.Pin}\t{l.LocalTime:yyyy-MM-dd HH:mm:ss}\t{l.Status}\t{l.Verify}"));
        var batch = TimeClockBatch.Create(device.CompanyId, device.Id, now, payload);
        db.TimeClockBatches.Add(batch);
        await receiver.ProcessAsync(device, batch, cancellationToken);
        return new TimeClockSyncResultDto(device.Id, probe.Records, fresh.Count, batch.CreatedCount, batch.DuplicateCount, batch.ErrorCount, batch.Id, now);
    }

    /// <summary>Worker: tải lần lượt mọi máy kết nối qua IP đang dùng của công ty hiện tại; lỗi của một máy không chặn máy khác. Trả số lượt mới tạo.</summary>
    public async Task<int> PullAllAsync(CancellationToken cancellationToken)
    {
        var ids = await db.TimeClockDevices.AsNoTracking()
            .Where(d => d.Status == TimeClockDeviceStatus.Active && d.ConnectionMode == TimeClockDeviceConnectionMode.Pull && d.NetworkAddress != null)
            .OrderBy(d => d.Name).Select(d => d.Id).ToListAsync(cancellationToken);
        var created = 0;
        foreach (var id in ids)
        {
            var device = await db.TimeClockDevices.FirstAsync(d => d.Id == id, cancellationToken);
            var result = await PullAsync(device, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            if (result.IsSuccess) created += result.Value.Created;
        }
        return created;
    }
}
