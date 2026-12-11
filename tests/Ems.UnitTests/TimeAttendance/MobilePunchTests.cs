using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Application.Push;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.MobilePunches;
using Ems.Modules.TimeAttendance.Domain;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>
/// App di động (KT-05 / GĐ 7, chốt 2026-11-14): chấm công GPS – trong vùng nhận ngay thành lượt gốc, ngoài vùng/vị trí giả/không vị trí vẫn ghi nhận nhưng
/// chờ duyệt; gửi lại cùng mã không tạo thêm (BR-INT-01); người chấm không tự duyệt (BR-WF-01). Thông báo đẩy Expo chỉ chứa câu chung.
/// </summary>
public sealed class MobilePunchTests : IDisposable
{
    // Bệnh viện (toạ độ minh hoạ) và một điểm cách khoảng 1,1 km về phía bắc.
    private const decimal HospitalLat = 16.467400m, HospitalLon = 107.590500m;

    private readonly TestApp _app = new();

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task<(Guid Employee, Guid User)> EmployeeWithAccountAsync(string code)
    {
        var employee = (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;
        var user = (await _app.Send(new CreateUserCommand(code.ToLowerInvariant(), "Employee", employee, null))).Value.Id;
        return (employee, user);
    }

    [Fact]
    public void Geofence_match_uses_haversine_distance_and_flags_mocked_or_missing_location()
    {
        var company = Guid.NewGuid();
        var main = AttendanceGeofence.Create(company, "CS1", "Cơ sở chính", HospitalLat, HospitalLon, 200, null);
        var branch = AttendanceGeofence.Create(company, "CS2", "Cơ sở 2", 16.477400m, 107.590500m, 300, null);
        Assert.InRange(GeoDistance.Meters(HospitalLat, HospitalLon, 16.477400m, 107.590500m), 1100, 1125); // 0,01° vĩ độ ≈ 1,11 km

        var inside = GeofenceMatch.Evaluate(new PunchLocation(16.468000m, 107.590500m, 15, false), [main, branch]);
        Assert.True(inside.Inside);
        Assert.Equal((main.Id, (int?)67, (string?)null), (inside.GeofenceId, inside.DistanceMeters, inside.ReviewReason));

        // Ở trong vùng thứ hai (bán kính lớn hơn) → khớp vùng chứa điểm, không phải vùng có tâm gần hơn.
        Assert.True(GeofenceMatch.Evaluate(new PunchLocation(16.475000m, 107.590500m, 10, false), [main, branch]).Inside);

        var outside = GeofenceMatch.Evaluate(new PunchLocation(16.472400m, 107.590500m, 10, false), [main, branch]);
        Assert.Equal((false, GeofenceMatch.OutsideZone), (outside.Inside, outside.ReviewReason));
        Assert.Equal(GeofenceMatch.Mocked, GeofenceMatch.Evaluate(new PunchLocation(16.468000m, 107.590500m, 5, true), [main]).ReviewReason);
        Assert.Equal(GeofenceMatch.NoLocation, GeofenceMatch.Evaluate(new PunchLocation(null, null, null, false), [main]).ReviewReason);
        main.SetActive(false);
        Assert.Equal(GeofenceMatch.NoZone, GeofenceMatch.Evaluate(new PunchLocation(16.468000m, 107.590500m, 5, false), [main]).ReviewReason);
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => AttendanceGeofence.Create(company, "X", "x", 95m, 0m, 200, null));
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => AttendanceGeofence.Create(company, "X", "x", 0m, 0m, 5, null));
    }

    [Fact]
    public async Task Punch_inside_zone_becomes_raw_punch_and_resend_does_not_duplicate()
    {
        var zone = await _app.Send(new CreateGeofenceCommand("CS1", "Cơ sở chính", HospitalLat, HospitalLon, null, null));
        Assert.True(zone.IsSuccess, zone.IsFailure ? zone.Error.Code : null);
        Assert.Equal(AttendanceGeofence.DefaultRadiusMeters, zone.Value.RadiusMeters);
        Assert.Equal("TIME_GEOFENCE_CODE_EXISTS", (await _app.Send(new CreateGeofenceCommand("CS1", "Trùng", HospitalLat, HospitalLon, 100, null))).Error.Code);

        var (employee, user) = await EmployeeWithAccountAsync("DD01");
        _app.User.UserId = user;
        var punch = await _app.Send(new RecordMobilePunchCommand("evt-1", _app.Clock.Now.AddMinutes(-1), 16.467500m, 107.590600m, 12, false, "Android 14 / EMS 1.0"));
        Assert.True(punch.IsSuccess, punch.IsFailure ? punch.Error.Code : null);
        Assert.Equal(("Accepted", "DD01", "Cơ sở chính"), (punch.Value.Punch.Status, punch.Value.EmployeeCode, punch.Value.GeofenceName));
        Assert.Equal(_app.Clock.Now, punch.Value.Punch.OccurredAt); // giờ máy chủ, không theo giờ điện thoại
        var raw = await _app.Time(db => db.AttendanceRaws.SingleAsync());
        Assert.Equal((employee, MobilePunch.RawSource, "evt-1", punch.Value.Punch.AttendanceRawId), (raw.EmployeeId, raw.Source, raw.SourceEventId, (Guid?)raw.Id));

        // Mất mạng, app gửi lại cùng mã → trả lượt cũ, không thêm lượt gốc.
        _app.Clock.Now = _app.Clock.Now.AddMinutes(2);
        var again = await _app.Send(new RecordMobilePunchCommand("evt-1", null, 16.467500m, 107.590600m, 12, false, null));
        Assert.Equal(punch.Value.Punch.Id, again.Value.Punch.Id);
        Assert.Equal(1, await _app.Time(db => db.AttendanceRaws.CountAsync()));
        Assert.Single((await _app.Send(new ListMyMobilePunchesQuery(null, null))).Value);

        // Mã lượt của người khác không dùng lại được.
        var (_, other) = await EmployeeWithAccountAsync("DD02");
        _app.User.UserId = other;
        Assert.Equal("TIME_MOBILE_PUNCH_EVENT_REUSED", (await _app.Send(new RecordMobilePunchCommand("evt-1", null, null, null, null, false, null))).Error.Code);
    }

    [Fact]
    public async Task Outside_zone_mocked_no_location_or_no_zone_is_blocked_when_off_zone_punching_is_off()
    {
        // 2026-12-11: công tắc Attendance:MobilePunch:AllowOutsideZone mặc định tắt → chặn, không ghi lượt, không ghi lượt gốc.
        var (_, user) = await EmployeeWithAccountAsync("DD01");
        _app.User.UserId = user;
        Assert.Equal("TIME_MOBILE_PUNCH_NO_ZONE", (await _app.Send(new RecordMobilePunchCommand("nz-1", null, HospitalLat, HospitalLon, 10, false, null))).Error.Code);

        await _app.Send(new CreateGeofenceCommand("CS1", "Cơ sở chính", HospitalLat, HospitalLon, 150, null));
        var outside = await _app.Send(new RecordMobilePunchCommand("out-1", null, 16.480000m, 107.590500m, 20, false, null));
        Assert.Equal(("TIME_MOBILE_PUNCH_OUTSIDE_ZONE", Ems.SharedKernel.Results.ErrorType.Conflict), (outside.Error.Code, outside.Error.Type));
        Assert.Contains("m)", outside.Error.Message); // kèm khoảng cách tới vùng gần nhất
        Assert.Equal("TIME_MOBILE_PUNCH_MOCKED", (await _app.Send(new RecordMobilePunchCommand("mock-1", null, HospitalLat, HospitalLon, 3, true, null))).Error.Code);
        Assert.Equal("TIME_MOBILE_PUNCH_NO_LOCATION", (await _app.Send(new RecordMobilePunchCommand("nogps-1", null, null, null, null, false, null))).Error.Code);
        Assert.Equal(0, await _app.Time(db => db.MobilePunches.CountAsync()));
        Assert.Equal(0, await _app.Time(db => db.AttendanceRaws.CountAsync()));

        // Trong vùng vẫn nhận ngay thành lượt gốc.
        var inside = await _app.Send(new RecordMobilePunchCommand("in-1", null, HospitalLat, HospitalLon, 10, false, null));
        Assert.Equal("Accepted", inside.Value.Punch.Status);
        Assert.Equal(1, await _app.Time(db => db.AttendanceRaws.CountAsync()));
    }

    [Fact]
    public async Task Outside_or_mocked_punch_waits_for_review_when_allowed_and_reviewer_cannot_review_own_punch()
    {
        _app.Settings.Values["Attendance:MobilePunch:AllowOutsideZone"] = "true"; // bật lại cách KT-05 (2026-11-14)
        await _app.Send(new CreateGeofenceCommand("CS1", "Cơ sở chính", HospitalLat, HospitalLon, 150, null));
        var (employee, user) = await EmployeeWithAccountAsync("DD01");
        var (_, manager) = await EmployeeWithAccountAsync("TK01");

        _app.User.UserId = user;
        var outside = (await _app.Send(new RecordMobilePunchCommand("out-1", null, 16.480000m, 107.590500m, 20, false, null))).Value;
        var mocked = (await _app.Send(new RecordMobilePunchCommand("mock-1", null, HospitalLat, HospitalLon, 3, true, null))).Value;
        var noGps = (await _app.Send(new RecordMobilePunchCommand("nogps-1", null, null, null, null, false, null))).Value;
        Assert.Equal(["Pending_Review", "Pending_Review", "Pending_Review"], new[] { outside.Punch.Status, mocked.Punch.Status, noGps.Punch.Status });
        Assert.Equal(new string?[] { GeofenceMatch.OutsideZone, GeofenceMatch.Mocked, GeofenceMatch.NoLocation },
            new[] { outside.Punch.ReviewReason, mocked.Punch.ReviewReason, noGps.Punch.ReviewReason });
        Assert.InRange(outside.Punch.DistanceMeters!.Value, 1350, 1450);
        Assert.Equal(0, await _app.Time(db => db.AttendanceRaws.CountAsync())); // chưa tính công
        // Người chấm không tự duyệt.
        Assert.Equal("TIME_MOBILE_PUNCH_SELF_REVIEW", (await _app.Send(new ReviewMobilePunchCommand(outside.Punch.Id, V(outside.RowVersion), true, null))).Error.Code);

        _app.User.UserId = manager;
        Assert.Equal(3, (await _app.Send(new ListMobilePunchesQuery(true, null, null, null))).Value.Count);
        var approved = await _app.Send(new ReviewMobilePunchCommand(outside.Punch.Id, V(outside.RowVersion), true, "Đi công tác Trạm y tế"));
        Assert.True(approved.IsSuccess, approved.IsFailure ? approved.Error.Code : null);
        Assert.Equal(("Accepted", manager), (approved.Value.Punch.Status, approved.Value.Punch.ReviewedByUserId));
        var raw = await _app.Time(db => db.AttendanceRaws.SingleAsync());
        Assert.Equal((employee, outside.Punch.OccurredAt), (raw.EmployeeId, raw.OccurredAt)); // thời điểm nhận ban đầu

        Assert.Equal(Ems.SharedKernel.Results.ErrorType.Validation, (await _app.Send(new ReviewMobilePunchCommand(mocked.Punch.Id, V(mocked.RowVersion), false, " "))).Error.Type);
        var rejected = await _app.Send(new ReviewMobilePunchCommand(mocked.Punch.Id, V(mocked.RowVersion), false, "Vị trí giả lập"));
        Assert.Equal("Rejected", rejected.Value.Punch.Status);
        Assert.Equal("TIME_MOBILE_PUNCH_NOT_PENDING",
            (await _app.Send(new ReviewMobilePunchCommand(mocked.Punch.Id, V(rejected.Value.RowVersion), true, null))).Error.Code);
        Assert.Equal(1, await _app.Time(db => db.AttendanceRaws.CountAsync()));
        Assert.Single((await _app.Send(new ListMobilePunchesQuery(true, null, null, null))).Value);

        // Quản lý phạm vi đơn vị không thấy/duyệt được nhân viên ngoài phạm vi.
        _app.Permissions.Scopes[TimePermissions.MobilePunchReview] = [new PermissionScope(ScopeTypes.Department, Guid.NewGuid())];
        Assert.Empty((await _app.Send(new ListMobilePunchesQuery(true, null, null, null))).Value);
        Assert.Equal(Ems.SharedKernel.Results.ErrorType.NotFound,
            (await _app.Send(new ReviewMobilePunchCommand(noGps.Punch.Id, V(noGps.RowVersion), true, null))).Error.Type);
    }

    [Fact]
    public async Task Account_without_employee_cannot_punch()
    {
        _app.User.UserId = Guid.NewGuid();
        Assert.Equal("TIME_MOBILE_PUNCH_NO_EMPLOYEE", (await _app.Send(new RecordMobilePunchCommand("x-1", null, HospitalLat, HospitalLon, 5, false, null))).Error.Code);
    }

    [Fact]
    public async Task Push_dispatcher_sends_generic_count_once_and_revokes_unregistered_devices()
    {
        var (_, user) = await EmployeeWithAccountAsync("DD01");
        _app.User.UserId = user;
        var token = "ExponentPushToken[abc123]";
        Assert.True((await _app.Send(new RegisterMobileDeviceCommand(token, "android", "Pixel 8"))).IsSuccess);
        Assert.Equal(Ems.SharedKernel.Results.ErrorType.Validation, (await _app.Send(new RegisterMobileDeviceCommand("not-a-token", "Android", null))).Error.Type);
        Assert.Equal(Ems.SharedKernel.Results.ErrorType.Validation, (await _app.Send(new RegisterMobileDeviceCommand(token, "Windows", null))).Error.Type);

        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        await _app.WithScope(async sp =>
        {
            await sp.GetRequiredService<INotificationPublisher>().PublishAsync(new NotificationRequest([user], "Equipment", Guid.NewGuid(), "Thiết bị X-Quang cần kiểm định", "P:1"));
            return await sp.GetRequiredService<INotificationPublisher>().PublishAsync(new NotificationRequest([user], "Equipment", Guid.NewGuid(), "Văn bản mới", "P:2"));
        });

        var provider = new RecordingPushProvider();
        Assert.Equal(1, await Dispatch(provider));
        var message = Assert.Single(provider.Sent);
        Assert.Equal((token, "EMS", "Bạn có 2 thông báo mới", 2), (message.Token, message.Title, message.Body, message.Badge));
        Assert.DoesNotContain("X-Quang", message.Body); // không đưa nội dung thông báo ra dịch vụ bên ngoài
        Assert.Equal(0, await Dispatch(provider)); // đã đẩy, không đẩy lại

        // Expo báo token hết hiệu lực → ngừng máy.
        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        await _app.WithScope(sp => sp.GetRequiredService<INotificationPublisher>().PublishAsync(new NotificationRequest([user], "Equipment", Guid.NewGuid(), "Mới", "P:3")));
        provider.Next = new PushTicket(false, "DeviceNotRegistered: gỡ app", DeviceGone: true);
        Assert.Equal(0, await Dispatch(provider));
        Assert.Equal(MobileDeviceStatus.Revoked, await _app.Eml(db => db.MobileDevices.Select(d => d.Status).SingleAsync()));

        // Đăng ký lại (mở app) dùng lại dòng cũ; đăng xuất ngừng đẩy.
        Assert.True((await _app.Send(new RegisterMobileDeviceCommand(token, "Android", null))).IsSuccess);
        Assert.Equal(1, await _app.Eml(db => db.MobileDevices.CountAsync()));
        Assert.False((await _app.Send(new UnregisterMobileDeviceCommand(token))).Value.Registered);
        Assert.Equal(MobileDeviceStatus.Revoked, await _app.Eml(db => db.MobileDevices.Select(d => d.Status).SingleAsync()));
    }

    [Fact]
    public void Expo_tickets_are_parsed_in_order()
    {
        var tickets = Ems.Modules.Communication.Infrastructure.Sending.ExpoPushResponse.Parse(
            """{"data":[{"status":"ok","id":"a"},{"status":"error","message":"not registered","details":{"error":"DeviceNotRegistered"}}]}""", 3);
        Assert.True(tickets[0].Success);
        Assert.True(tickets[1].DeviceGone);
        Assert.False(tickets[2].Success);
    }

    private Task<int> Dispatch(IPushProvider provider, int batch = 100) => _app.WithScope(sp =>
        new PushDispatcher(sp.GetRequiredService<ICommunicationDbContext>(), [provider], Options.Create(new PushOptions { Mode = "Test" }),
            NullLogger<PushDispatcher>.Instance).RunAsync(batch, CancellationToken.None));

    /// <summary>Sửa lỗi 2026-11-29: máy không có thông báo mới không chiếm chỗ trong lô – trước đây lô lấy N máy mốc cũ nhất, máy sau không bao giờ được đẩy.</summary>
    [Fact]
    public async Task Push_batch_only_picks_devices_with_new_notifications()
    {
        var idle = new List<Guid>();
        foreach (var code in new[] { "DD01", "DD02", "DD03" })
        {
            var (_, u) = await EmployeeWithAccountAsync(code);
            _app.User.UserId = u;
            Assert.True((await _app.Send(new RegisterMobileDeviceCommand($"ExponentPushToken[{code}]", "Android", null))).IsSuccess);
            idle.Add(u);
        }
        var busy = idle[^1];
        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        await _app.WithScope(sp => sp.GetRequiredService<INotificationPublisher>().PublishAsync(
            new NotificationRequest([busy], "Equipment", Guid.NewGuid(), "Mới", "BATCH:1")));

        var provider = new RecordingPushProvider();
        Assert.Equal(1, await Dispatch(provider, batch: 1)); // lô 1 máy vẫn trúng máy có thông báo mới
        Assert.Equal("ExponentPushToken[DD03]", Assert.Single(provider.Sent).Token);
    }

    /// <summary>
    /// Đa ngôn ngữ (ADR-0013): thông báo và câu đẩy tạo theo ngôn ngữ của TỪNG người nhận (lưu theo tài khoản), không theo người thao tác.
    /// </summary>
    [Fact]
    public async Task Notifications_and_push_follow_each_recipient_language()
    {
        Texts.UseProvider(Ems.BuildingBlocks.Infrastructure.Localization.EmsTextProvider.For(null));
        var (_, vietnamese) = await EmployeeWithAccountAsync("DD01");
        var (_, english) = await EmployeeWithAccountAsync("DD02");
        foreach (var (user, token) in new[] { (vietnamese, "ExponentPushToken[vi]"), (english, "ExponentPushToken[en]") })
        {
            _app.User.UserId = user;
            Assert.True((await _app.Send(new RegisterMobileDeviceCommand(token, "Android", null))).IsSuccess);
        }
        Assert.True((await _app.Send(new SetMyLanguageCommand("en"))).IsSuccess); // tài khoản thứ hai chọn tiếng Anh

        _app.Clock.Now = _app.Clock.Now.AddMinutes(1);
        await _app.WithScope(sp => sp.GetRequiredService<INotificationPublisher>().PublishAsync(NotificationRequest.Localized([vietnamese, english],
            "Equipment", Guid.NewGuid(), () => Texts.F("Không tìm thấy {0} trong phạm vi quyền.", "X"), "LANG:1")));

        var titles = await _app.WithScope(sp => sp.GetRequiredService<ICommunicationDbContext>().Notifications.IgnoreQueryFilters()
            .Where(n => n.DeduplicationKey.StartsWith("LANG:1")).ToDictionaryAsync(n => n.UserId, n => n.Title));
        Assert.Equal("Không tìm thấy X trong phạm vi quyền.", titles[vietnamese]);
        Assert.Equal("X was not found within your access scope.", titles[english]);

        var provider = new RecordingPushProvider();
        Assert.Equal(2, await _app.WithScope(sp => new PushDispatcher(sp.GetRequiredService<ICommunicationDbContext>(), [provider],
            Options.Create(new PushOptions { Mode = "Test" }), NullLogger<PushDispatcher>.Instance,
            sp.GetRequiredService<Ems.BuildingBlocks.Application.Localization.IUserLanguages>()).RunAsync(100, CancellationToken.None)));
        var bodies = provider.Sent.ToDictionary(m => m.Token, m => m.Body);
        Assert.Equal("Bạn có 1 thông báo mới", bodies["ExponentPushToken[vi]"]);
        Assert.NotEqual("Bạn có 1 thông báo mới", bodies["ExponentPushToken[en]"]);
        Assert.Contains("1", bodies["ExponentPushToken[en]"]);
    }

    private sealed class RecordingPushProvider : IPushProvider
    {
        public List<PushMessage> Sent { get; } = [];

        public PushTicket? Next { get; set; }

        public string Mode => "Test";

        public Task<IReadOnlyList<PushTicket>> SendAsync(IReadOnlyList<PushMessage> messages, PushOptions options, CancellationToken cancellationToken)
        {
            Sent.AddRange(messages);
            return Task.FromResult<IReadOnlyList<PushTicket>>(messages.Select(_ => Next ?? new PushTicket(true, null)).ToList());
        }
    }

    public void Dispose() => _app.Dispose();
}
