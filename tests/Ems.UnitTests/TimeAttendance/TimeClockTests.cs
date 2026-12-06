using System.Net;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.TimeAttendance.Application.TimeClocks;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>Máy chấm công LAN (chốt 2026-11-14: ZKTeco đẩy ADMS/iClock) – FR-TIME-002 (UAT-026: nhập lại cùng sự kiện không tạo thêm lượt).</summary>
public sealed class TimeClockTests : IDisposable
{
    private readonly TestApp _app = new();

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    [Fact]
    public void Attendance_log_lines_are_parsed_with_line_numbers_and_errors()
    {
        var (lines, errors) = ZkAttendanceLine.Parse("101\t2026-11-10 07:58:12\t0\t1\t0\t0\r\n\r\nxx\tngay sai\n102\t2026-11-10 22:01:00\t1\t15\n");
        Assert.Equal(2, lines.Count);
        Assert.Equal(("101", new DateTime(2026, 11, 10, 7, 58, 12), "101|20261110075812"), (lines[0].Pin, lines[0].LocalTime, lines[0].SourceEventId));
        Assert.Equal(4, lines[1].LineNumber);
        Assert.Contains("Dòng 3", Assert.Single(errors));
    }

    [Fact]
    public void Allowed_address_supports_single_ip_and_cidr()
    {
        var device = TimeClockDevice.Create(Guid.NewGuid(), "ZK1", "Cổng chính", null, 420, "192.168.1.0/24");
        Assert.True(device.Accepts(IPAddress.Parse("192.168.1.77")));
        Assert.True(device.Accepts(IPAddress.Parse("::ffff:192.168.1.5")));
        Assert.False(device.Accepts(IPAddress.Parse("192.168.2.1")));
        Assert.False(device.Accepts(null));
        // Chốt bảo mật 2026-12-06 (đổi quy tắc cũ "bỏ trống = không giới hạn"): chưa khai địa chỉ được phép → từ chối mọi nguồn.
        Assert.False(TimeClockDevice.Create(Guid.NewGuid(), "ZK2", "x", null, 420, null).Accepts(IPAddress.Parse("10.0.0.1")));
        Assert.Equal(ErrorType.Validation, Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() =>
            TimeClockDevice.Create(Guid.NewGuid(), "ZK3", "x", null, 420, "192.168.1.0/40")).Error.Type);
        // Giờ máy (không múi giờ) quy theo múi giờ khai báo của máy, không theo giờ máy chủ (NFR-TIME-001).
        Assert.Equal(new DateTimeOffset(2026, 11, 10, 0, 58, 0, TimeSpan.Zero), device.ToInstant(new DateTime(2026, 11, 10, 7, 58, 0)));
    }

    [Fact]
    public async Task Device_push_creates_raw_punches_once_and_unknown_pins_are_reprocessed_after_enrollment()
    {
        var nurse = (await _app.Send(new CreateEmployeeCommand("DD01", "Điều dưỡng A", null, null, null, null, null))).Value.Id;
        var doctor = (await _app.Send(new CreateEmployeeCommand("BS01", "Bác sĩ B", null, null, null, null, null))).Value.Id;
        var device = await _app.Send(new CreateTimeClockDeviceCommand("ZKTECO-01", "Khoa Cấp cứu", null, null, "192.168.10.0/24"));
        Assert.True(device.IsSuccess, device.IsFailure ? device.Error.Code : null);
        Assert.Equal(420, device.Value.Device.TimeZoneOffsetMinutes);
        Assert.Equal("TIME_CLOCK_SERIAL_EXISTS", (await _app.Send(new CreateTimeClockDeviceCommand("ZKTECO-01", "Trùng", null, null, null))).Error.Code);
        Assert.True((await _app.Send(new CreateTimeClockEnrollmentCommand(nurse, "1001"))).IsSuccess);
        Assert.Equal("TIME_CLOCK_PIN_EXISTS", (await _app.Send(new CreateTimeClockEnrollmentCommand(doctor, "1001"))).Error.Code);

        // PIN 1001 → DD01 theo mã chấm công; PIN "DD01" = mã nhân viên; PIN 2002 chưa gán → lỗi, giữ nguyên văn trong lô.
        const string payload = "1001\t2026-11-10 07:58:00\t0\t1\nDD01\t2026-11-10 17:02:00\t1\t1\n2002\t2026-11-10 07:45:00\t0\t1\n";
        var lines = await Receive(device.Value.Device.Id, payload);
        Assert.Equal(3, lines);
        var raws = await _app.Time(db => db.AttendanceRaws.OrderBy(r => r.OccurredAt).ToListAsync());
        Assert.Equal(2, raws.Count);
        Assert.All(raws, r => Assert.Equal((nurse, "ZK:ZKTECO-01"), (r.EmployeeId, r.Source)));
        Assert.Equal(new DateTimeOffset(2026, 11, 10, 7, 58, 0, TimeSpan.FromHours(7)), raws[0].OccurredAt);
        var batch = await _app.Time(db => db.TimeClockBatches.SingleAsync());
        Assert.Equal((3, 2, 0, 1), (batch.LineCount, batch.CreatedCount, batch.DuplicateCount, batch.ErrorCount));
        Assert.Contains("PIN 2002", batch.ErrorDetail);
        Assert.Equal(payload, batch.Payload); // dữ liệu gốc được bảo toàn

        // Máy gửi lại (vd sau khi mất mạng): không tạo thêm lượt (UAT-026).
        await Receive(device.Value.Device.Id, payload);
        Assert.Equal(2, await _app.Time(db => db.AttendanceRaws.CountAsync()));

        // Bổ sung mã chấm công rồi xử lý lại lô đầu: chỉ thêm lượt còn thiếu.
        Assert.True((await _app.Send(new CreateTimeClockEnrollmentCommand(doctor, "2002"))).IsSuccess);
        var reprocessed = await _app.Send(new ReprocessTimeClockBatchCommand(batch.Id));
        Assert.True(reprocessed.IsSuccess, reprocessed.IsFailure ? reprocessed.Error.Code : null);
        Assert.Equal((3, 0, 0), (reprocessed.Value.CreatedCount, reprocessed.Value.DuplicateCount, reprocessed.Value.ErrorCount));
        Assert.Equal(3, await _app.Time(db => db.AttendanceRaws.CountAsync()));

        var list = (await _app.Send(new ListTimeClockDevicesQuery())).Value;
        Assert.True(Assert.Single(list).Online); // vừa liên lạc
        Assert.Equal(2, (await _app.Send(new ListTimeClockEnrollmentsQuery(null))).Value.Count);
    }

    [Fact]
    public async Task Unregistered_inactive_or_foreign_address_devices_are_refused()
    {
        var created = (await _app.Send(new CreateTimeClockDeviceCommand("ZK-LAN", "Hành chính", null, null, "10.1.1.10"))).Value;
        await _app.WithScope(async sp =>
        {
            var receiver = sp.GetRequiredService<TimeClockReceiver>();
            Assert.Null(await receiver.IdentifyAsync("KHONG-CO", IPAddress.Parse("10.1.1.10"), default));
            var ok = await receiver.IdentifyAsync("ZK-LAN", IPAddress.Parse("10.1.1.10"), default);
            Assert.True(ok!.Active && ok.AddressAllowed);
            Assert.False((await receiver.IdentifyAsync("ZK-LAN", IPAddress.Parse("10.1.1.11"), default))!.AddressAllowed);
            return 0;
        });
        await _app.Send(new SetTimeClockDeviceActiveCommand(created.Device.Id, V(created.RowVersion), false));
        Assert.False(await _app.WithScope(async sp =>
            (await sp.GetRequiredService<TimeClockReceiver>().IdentifyAsync("ZK-LAN", IPAddress.Parse("10.1.1.10"), default))!.Active));
    }

    private Task<int> Receive(Guid deviceId, string payload) =>
        _app.WithScope(sp => sp.GetRequiredService<TimeClockReceiver>().ReceiveAttendanceAsync(deviceId, payload, IPAddress.Parse("192.168.10.20"), default));

    public void Dispose() => _app.Dispose();
    [Fact]
    public async Task Push_devices_require_an_allowed_address_but_pull_devices_do_not()
    {
        // Chốt bảo mật 2026-12-06: máy tự đẩy chưa khai địa chỉ được phép thì không lưu / không bật được; máy EMS kết nối qua IP không bị ảnh hưởng.
        var noAddress = await _app.Send(new CreateTimeClockDeviceCommand("ZK-PUSH-1", "Cổng phụ", null, null, null));
        Assert.Equal(ErrorType.Validation, noAddress.Error.Type);
        Assert.True(noAddress.Error.FieldErrors!.ContainsKey("allowedAddress"));
        var push = (await _app.Send(new CreateTimeClockDeviceCommand("ZK-PUSH-2", "Cổng chính", null, null, "192.168.1.50"))).Value;
        Assert.True(push.Device.Id != Guid.Empty);
    }

    [Fact]
    public void Push_device_without_address_cannot_be_activated_and_refuses_every_source()
    {
        var device = TimeClockDevice.Create(Guid.NewGuid(), "ZK-OLD", "Máy cũ", null, 420, null); // dữ liệu cũ chưa khai địa chỉ
        Assert.False(device.Accepts(IPAddress.Parse("192.168.1.9")));
        Assert.Equal(ErrorType.Validation, Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => device.SetActive(true)).Error.Type);
        device.SetActive(false); // ngừng dùng thì vẫn được
        Assert.False(device.IsActive);
        // Chuyển sang EMS kết nối qua IP (Pull) không cần địa chỉ được phép – máy không gửi dữ liệu đẩy.
        device.SetConnection(TimeClockDeviceConnectionMode.Pull, "192.168.1.201", null, null);
        device.SetActive(true);
        Assert.True(device.IsActive);
    }

}
