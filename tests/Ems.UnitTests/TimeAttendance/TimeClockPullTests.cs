using System.Net;
using System.Net.Sockets;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.TimeClocks;
using Ems.Modules.TimeAttendance.Domain;
using Ems.Modules.TimeAttendance.Infrastructure.TimeClocks;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.Tools.TimeClockSimulator;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>
/// Chốt 2026-11-23: EMS tìm/kết nối máy chấm công qua IP tĩnh cài trên máy và tải lượt (giao thức TCP ZKTeco); lượt từ máy mặc định hợp lệ.
/// Kiểm với máy giả lập (tools/TimeClockSimulator) trên 127.0.0.1 – máy thật thử khi triển khai.
/// </summary>
public sealed class TimeClockPullTests : IAsyncDisposable
{
    private readonly TestApp _app = new();
    private static readonly DateTime Day = new(2026, 11, 10); // TestApp: 10/11/2026 10:00 giờ VN

    private static ZkTcpConnector Connector() =>
        new(Options.Create(new TimeOptions { TimeClock = new TimeClockOptions { ConnectTimeoutSeconds = 2, ReadTimeoutSeconds = 5 } }));

    // ---- Giao thức ----

    [Fact]
    public void Packet_checksum_time_encoding_and_comm_key_follow_the_zk_protocol()
    {
        // Gói CMD_CONNECT phiên 0, số thứ tự 0: checksum = 65534 − 1000 (bù của tổng các từ 16 bit).
        var packet = ZkSession.BuildPacket(ZkSession.CmdConnect, 0, 0, []);
        Assert.Equal(ZkSession.TcpMagic, packet[..4]);
        Assert.Equal(8, BitConverter.ToInt32(packet, 4));
        Assert.Equal(65534 - 1000, BitConverter.ToUInt16(packet, 10));
        var t = new DateTime(2026, 11, 10, 7, 58, 12);
        Assert.Equal(t, ZkSession.DecodeTime(ZkSession.EncodeTime(t)));
        Assert.Equal(4, ZkSession.MakeCommKey(123, 0x1234).Length);
        Assert.Equal(50, ZkSession.MakeCommKey(123, 0x1234)[2]); // byte thứ 3 = ticks
        Assert.NotEqual(ZkSession.MakeCommKey(123, 1), ZkSession.MakeCommKey(124, 1));
    }

    [Fact]
    public async Task Probe_reads_serial_model_time_and_counts_and_attendance_in_both_record_formats()
    {
        await using var device = new ZkDeviceSimulator("ZK-A01") { DeviceTime = Day.AddHours(10) };
        device.Add(new SimulatedPunch("1001", Day.AddHours(7.5)), new SimulatedPunch("BS01", Day.AddHours(8), 0, 15));
        var probe = await Connector().ProbeAsync("127.0.0.1", device.Port, null, CancellationToken.None);
        Assert.Equal(("ZK-A01", "MB360 (giả lập)", 2, 2), (probe.SerialNumber, probe.DeviceName, probe.Users, probe.Records));
        Assert.Equal("Ver 6.60 Sim", probe.Firmware);
        Assert.Equal(Day.AddHours(10), probe.DeviceTime);

        var (_, logs) = await Connector().ReadAttendanceAsync("127.0.0.1", device.Port, null, CancellationToken.None);
        Assert.Equal([("1001", Day.AddHours(7.5)), ("BS01", Day.AddHours(8))], logs.Select(l => (l.Pin, l.LocalTime)));
        Assert.Equal(15, logs[1].Punch);

        // Máy đời cũ: bản ghi 8 byte chỉ có số thứ tự người dùng → EMS đọc danh sách người dùng để ra PIN.
        await using var legacy = new ZkDeviceSimulator("ZK-OLD", legacyRecords: true);
        legacy.Add(new SimulatedPunch("2002", Day.AddHours(6)), new SimulatedPunch("1001", Day.AddHours(6.5)));
        var (_, old) = await Connector().ReadAttendanceAsync("127.0.0.1", legacy.Port, null, CancellationToken.None);
        Assert.Equal(["2002", "1001"], old.Select(l => l.Pin));
    }

    [Fact]
    public async Task Comm_key_is_required_when_set_on_the_device_and_unreachable_address_fails_fast()
    {
        await using var device = new ZkDeviceSimulator("ZK-KEY", commKey: 4321);
        var missing = await Assert.ThrowsAsync<TimeClockConnectionException>(() => Connector().ProbeAsync("127.0.0.1", device.Port, null, CancellationToken.None));
        Assert.Contains("mật khẩu kết nối", missing.Message);
        await Assert.ThrowsAsync<TimeClockConnectionException>(() => Connector().ProbeAsync("127.0.0.1", device.Port, 1111, CancellationToken.None));
        Assert.Equal("ZK-KEY", (await Connector().ProbeAsync("127.0.0.1", device.Port, 4321, CancellationToken.None)).SerialNumber);

        var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop(); // cổng không còn ai nghe
        await Assert.ThrowsAsync<TimeClockConnectionException>(() => Connector().ProbeAsync("127.0.0.1", port, null, CancellationToken.None));
    }

    // ---- Khai báo máy, tìm máy, đồng bộ ----

    [Fact]
    public void Pull_connection_needs_a_valid_static_ip_and_port_range()
    {
        var device = TimeClockDevice.Create(Guid.NewGuid(), "ZK1", "Cổng", null, 420, null);
        Assert.Equal(TimeClockDeviceConnectionMode.Push, device.ConnectionMode); // máy khai báo kiểu cũ giữ máy tự đẩy
        Assert.Equal(ErrorType.Validation, Assert.Throws<DomainException>(() => device.SetConnection(TimeClockDeviceConnectionMode.Pull, null, null, null)).Error.Type);
        Assert.Contains("không hợp lệ", Assert.Throws<DomainException>(() => device.SetConnection(TimeClockDeviceConnectionMode.Pull, "may-cham-cong", null, null)).Error.Message);
        Assert.Contains("65535", Assert.Throws<DomainException>(() => device.SetConnection(TimeClockDeviceConnectionMode.Pull, "192.168.1.201", 70000, null)).Error.Message);
        device.SetConnection(TimeClockDeviceConnectionMode.Pull, " 192.168.1.201 ", null, 0);
        Assert.Equal(("192.168.1.201", 4370, true), (device.NetworkAddress, device.EffectivePort, device.IsPull));
    }

    [Fact]
    public async Task Pull_device_is_found_by_ip_registered_without_typing_serial_and_sync_imports_only_new_punches()
    {
        await using var clock = new ZkDeviceSimulator("ZK-CC01", commKey: 77);
        var nurse = (await _app.Send(new CreateEmployeeCommand("DD01", "Điều dưỡng A", null, null, null, null, null))).Value.Id;
        Assert.True((await _app.Send(new CreateTimeClockEnrollmentCommand(nurse, "1001"))).IsSuccess);
        clock.Add(new SimulatedPunch("1001", Day.AddHours(7)), new SimulatedPunch("DD01", Day.AddHours(9.5), 1),
            new SimulatedPunch("1001", Day.AddDays(-90).AddHours(7))); // quá cửa sổ lần tải đầu (62 ngày) – bỏ qua

        var probe = (await _app.Send(new ProbeTimeClockQuery("127.0.0.1", clock.Port, 77))).Value;
        Assert.Equal(("ZK-CC01", 3, (Guid?)null), (probe.SerialNumber, probe.Records, probe.RegisteredDeviceId));

        // Pull, bỏ trống số serial → EMS đọc từ máy; mật khẩu kết nối không trả về API.
        var created = await _app.Send(new CreateTimeClockDeviceCommand(null, "Khoa Cấp cứu", null, null, null, TimeClockDeviceConnectionMode.Pull,
            "127.0.0.1", clock.Port, 77));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);
        var view = created.Value;
        Assert.Equal(("ZK-CC01", "Pull", (int?)null, true), (view.Device.SerialNumber, view.Device.ConnectionMode, view.Device.CommKey, view.HasCommKey));
        Assert.Equal(view.Device.Id, (await _app.Send(new ProbeTimeClockQuery("127.0.0.1", clock.Port, 77))).Value.RegisteredDeviceId);

        var first = (await _app.Send(new SyncTimeClockCommand(view.Device.Id))).Value;
        Assert.Equal((3, 2, 2, 0), (first.RecordsOnDevice, first.NewLines, first.Created, first.Errors));
        var raws = await _app.Time(db => db.AttendanceRaws.OrderBy(r => r.OccurredAt).ToListAsync());
        Assert.All(raws, r => Assert.Equal(nurse, r.EmployeeId)); // PIN 1001 theo mã chấm công, PIN DD01 = mã nhân viên
        Assert.Equal(new DateTimeOffset(Day.AddHours(7), TimeSpan.FromHours(7)), raws[0].OccurredAt);

        // Lần sau: không có lượt mới → không tạo lô; có lượt mới → chỉ lượt đó.
        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        var again = (await _app.Send(new SyncTimeClockCommand(view.Device.Id))).Value;
        Assert.Equal((0, (Guid?)null), (again.NewLines, again.BatchId));
        clock.Add(new SimulatedPunch("1001", Day.AddHours(11)));
        var third = (await _app.Send(new SyncTimeClockCommand(view.Device.Id))).Value;
        Assert.Equal((1, 1), (third.NewLines, third.Created));
        Assert.Equal(3, await _app.Time(db => db.AttendanceRaws.CountAsync()));
        Assert.Equal(2, await _app.Time(db => db.TimeClockBatches.CountAsync()));

        var device = await _app.Time(db => db.TimeClockDevices.SingleAsync());
        Assert.Equal((_app.Clock.Now, (string?)null), (device.LastSyncAt, device.LastSyncError));
        Assert.Equal(_app.Clock.Now, device.LastSeenAt); // tải thành công = máy đang liên lạc được
    }

    [Fact]
    public async Task Sync_records_failures_on_the_device_and_rejects_push_or_wrong_machine()
    {
        await using var right = new ZkDeviceSimulator("ZK-X1");
        await using var other = new ZkDeviceSimulator("ZK-OTHER");
        var created = (await _app.Send(new CreateTimeClockDeviceCommand(null, "Cổng A", null, null, null, TimeClockDeviceConnectionMode.Pull,
            "127.0.0.1", right.Port))).Value;
        var push = (await _app.Send(new CreateTimeClockDeviceCommand("ZK-PUSH", "Máy tự đẩy", null, null, "192.168.1.60"))).Value;
        Assert.Equal("Push", push.Device.ConnectionMode); // không ghi cách kết nối, không có IP = máy tự đẩy (lời gọi cũ)
        Assert.Equal("TIME_CLOCK_NOT_PULL", (await _app.Send(new SyncTimeClockCommand(push.Device.Id))).Error.Code);

        // IP trỏ sang máy khác (serial khác) → không nhận lượt, ghi lỗi vào máy.
        var moved = await _app.Send(new UpdateTimeClockDeviceCommand(created.Device.Id, V(created.RowVersion), "Cổng A", null, null, null,
            TimeClockDeviceConnectionMode.Pull, "127.0.0.1", other.Port));
        Assert.True(moved.IsSuccess, moved.IsFailure ? moved.Error.Message : null);
        Assert.Equal("TIME_CLOCK_SERIAL_MISMATCH", (await _app.Send(new SyncTimeClockCommand(created.Device.Id))).Error.Code);
        Assert.Contains("ZK-OTHER", (await _app.Time(db => db.TimeClockDevices.SingleAsync(d => d.Id == created.Device.Id))).LastSyncError);

        // Máy tắt: lỗi kết nối, Worker vẫn chạy các máy khác.
        await other.DisposeAsync();
        Assert.Equal("TIME_CLOCK_UNREACHABLE", (await _app.Send(new SyncTimeClockCommand(created.Device.Id))).Error.Code);
        Assert.Equal(0, await _app.WithScope(sp => sp.GetRequiredService<TimeClockPuller>().PullAllAsync(CancellationToken.None)));
        Assert.StartsWith("không mở được 127.0.0.1", (await _app.Time(db => db.TimeClockDevices.SingleAsync(d => d.Id == created.Device.Id))).LastSyncError!,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Probe_rejects_bad_address_and_reports_unreachable_machine()
    {
        Assert.Equal(ErrorType.Validation, (await _app.Send(new ProbeTimeClockQuery("may-cham-cong", null, null))).Error.Type);
        var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();
        Assert.Equal("TIME_CLOCK_UNREACHABLE", (await _app.Send(new ProbeTimeClockQuery("127.0.0.1", port, null))).Error.Code);
    }

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    public ValueTask DisposeAsync()
    {
        _app.Dispose();
        return ValueTask.CompletedTask;
    }
}
