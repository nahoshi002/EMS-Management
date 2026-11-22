using System.Net;
using System.Security.Claims;
using System.Text;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.TimeClocks;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Infrastructure;

/// <summary>Máy chấm công LAN (chốt 2026-11-14): quản trị qua /api/v1 và giao thức đẩy ZKTeco ADMS/iClock ở /iclock.</summary>
internal static class TimeClockEndpoints
{
    public static void MapAdmin(IEndpointRouteBuilder api)
    {
        var devices = api.MapResource("Time_Clock_Device", "TIME");
        devices.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListTimeClockDevicesQuery(), ct)).ToOk(http))
            .WithSummary("Máy chấm công: trạng thái kết nối, lô gần nhất, số lô lỗi");
        devices.MapPost("/", async (SaveTimeClockDeviceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!TryMode(b.ConnectionMode, out var mode, out var error)) return ProblemFactory.ToResult(http, error);
                return (await sender.Send(new CreateTimeClockDeviceCommand(b.SerialNumber, b.Name, b.DepartmentId, b.TimeZoneOffsetMinutes, b.AllowedAddress, mode,
                        b.NetworkAddress, b.Port, b.CommKey), ct))
                    .ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Time_Clock_Device/{x.Device.Id}");
            })
            .WithSummary("Khai báo máy: Pull (EMS kết nối IP tĩnh cài trên máy – bỏ trống serial thì EMS đọc từ máy) hoặc Push (máy tự đẩy, cần serial); "
                         + "không ghi cách kết nối: có IP = Pull, không IP = Push");
        devices.MapPatch("/{id:guid}", async (Guid id, SaveTimeClockDeviceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!TryMode(b.ConnectionMode, out var mode, out var error)) return ProblemFactory.ToResult(http, error);
                return await sender.SendVersionedAsync(http, v => new UpdateTimeClockDeviceCommand(id, v, b.Name, b.DepartmentId, b.TimeZoneOffsetMinutes,
                    b.AllowedAddress, mode, b.NetworkAddress, b.Port, b.CommKey, b.ClearCommKey == true), ct);
            })
            .WithSummary("Sửa máy (If-Match) – không đổi số serial; mật khẩu kết nối trống = giữ nguyên, ClearCommKey = bỏ");
        devices.MapPost("/Probe", async (ProbeTimeClockRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ProbeTimeClockQuery(b.NetworkAddress, b.Port, b.CommKey), ct)).ToOk(http))
            .Produces<TimeClockProbeDto>()
            .WithSummary("Tìm máy qua IP tĩnh cài trên máy (cổng trống = 4370): số serial, model, firmware, giờ máy, số người/lượt; đã đăng ký chưa");
        devices.MapPost("/{id:guid}/Sync", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SyncTimeClockCommand(id), ct)).ToOk(http))
            .Produces<TimeClockSyncResultDto>()
            .WithSummary("Đồng bộ ngay: tải lượt mới từ máy kết nối qua IP (Worker cũng tải định kỳ) – không xóa dữ liệu trên máy");
        devices.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetTimeClockDeviceActiveCommand(id, v, false), ct))
            .WithSummary("Ngừng nhận dữ liệu từ máy (If-Match)");
        devices.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetTimeClockDeviceActiveCommand(id, v, true), ct))
            .WithSummary("Nhận lại dữ liệu từ máy (If-Match)");
        devices.MapGet("/{id:guid}/Batch", async (Guid id, [FromQuery(Name = "Errors_Only")] bool? errorsOnly, ISender sender, HttpContext http,
                CancellationToken ct) => (await sender.Send(new ListTimeClockBatchesQuery(id, errorsOnly == true), ct)).ToOk(http))
            .WithSummary("Nhật ký đồng bộ của máy (200 lô gần nhất)");

        api.MapResource("Time_Clock_Batch", "TIME").MapPost("/{id:guid}/Reprocess", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ReprocessTimeClockBatchCommand(id), ct)).ToOk(http))
            .WithSummary("Xử lý lại lô (sau khi bổ sung mã chấm công) – lượt đã nhận báo trùng, không tạo thêm");

        var enrollments = api.MapResource("Time_Clock_Enrollment", "TIME");
        enrollments.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid? employeeId, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListTimeClockEnrollmentsQuery(employeeId), ct)).ToOk(http))
            .WithSummary("Mã chấm công (PIN trên máy) của nhân viên; không khai báo thì PIN = mã nhân viên");
        enrollments.MapPost("/", async (SaveTimeClockEnrollmentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateTimeClockEnrollmentCommand(b.EmployeeId, b.Pin), ct))
                .ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Time_Clock_Enrollment/{x.Enrollment.Id}"))
            .WithSummary("Gán mã chấm công cho nhân viên (một PIN đang dùng – một người)");
        enrollments.MapPost("/{id:guid}/Revoke", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new RevokeTimeClockEnrollmentCommand(id, v), ct))
            .WithSummary("Thu hồi mã chấm công (If-Match)");
    }

    /// <summary>
    /// Giao thức ZKTeco "ADMS"/iClock (máy tự đẩy): GET /iclock/cdata (bắt tay, nhận cấu hình), POST /iclock/cdata?table=ATTLOG (lượt chấm công),
    /// GET /iclock/getrequest (nhịp, lấy lệnh), POST /iclock/devicecmd (kết quả lệnh). Phản hồi text/plain theo giao thức. Máy chưa đăng ký, đã ngừng
    /// hoặc ngoài IP cho phép → 403 (máy giữ dữ liệu và thử lại).
    /// </summary>
    public static void MapDevice(IEndpointRouteBuilder app)
    {
        var iclock = app.MapGroup("/iclock").AllowAnonymous().ExcludeFromDescription()
            .WithMetadata(new RequestSizeLimitAttribute(5L * 1024 * 1024));

        iclock.MapGet("/cdata", async (HttpContext http, TimeClockReceiver receiver, IOptions<TimeOptions> options, CancellationToken ct) =>
        {
            var device = await AuthorizeAsync(http, receiver, options.Value.TimeClock, ct);
            if (device is null) return Forbidden();
            await receiver.TouchAsync(device.DeviceId, Remote(http, options.Value.TimeClock), Info(http.Request), ct);
            var offset = await OffsetHoursAsync(http, device);
            var sn = http.Request.Query["SN"].ToString();
            // Cấu hình gửi máy: đẩy ngay từng lượt (Realtime=1), chỉ bảng chấm công; ATTLOGStamp=None = gửi lại phần chưa xác nhận (EMS chống trùng).
            return Text($"GET OPTION FROM: {sn}\nATTLOGStamp=None\nOPERLOGStamp=9999\nATTPHOTOStamp=None\nErrorDelay=60\nDelay=30\n"
                        + $"TransTimes=00:00;14:05\nTransInterval=1\nTransFlag=TransData AttLog\nTimeZone={offset}\nRealtime=1\nEncrypt=None\n");
        });

        iclock.MapPost("/cdata", async (HttpContext http, TimeClockReceiver receiver, IOptions<TimeOptions> options, ILoggerFactory logs, CancellationToken ct) =>
        {
            var device = await AuthorizeAsync(http, receiver, options.Value.TimeClock, ct);
            if (device is null) return Forbidden();
            using var reader = new StreamReader(http.Request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync(ct);
            var table = http.Request.Query["table"].ToString();
            if (!string.Equals(table, "ATTLOG", StringComparison.OrdinalIgnoreCase))
            {
                // Nhật ký thao tác, ảnh… không thuộc phạm vi: xác nhận để máy không gửi lại.
                await receiver.TouchAsync(device.DeviceId, Remote(http, options.Value.TimeClock), null, ct);
                return Text("OK");
            }
            var lines = await receiver.ReceiveAttendanceAsync(device.DeviceId, body, Remote(http, options.Value.TimeClock), ct);
            logs.CreateLogger("TimeClock").LogInformation("Máy {Serial} gửi {Lines} dòng ATTLOG.", http.Request.Query["SN"].ToString(), lines);
            return Text($"OK: {lines}");
        });

        iclock.MapGet("/getrequest", async (HttpContext http, TimeClockReceiver receiver, IOptions<TimeOptions> options, CancellationToken ct) =>
        {
            var device = await AuthorizeAsync(http, receiver, options.Value.TimeClock, ct);
            if (device is null) return Forbidden();
            await receiver.TouchAsync(device.DeviceId, Remote(http, options.Value.TimeClock), Info(http.Request), ct);
            return Text("OK"); // chưa gửi lệnh xuống máy
        });

        iclock.MapPost("/devicecmd", async (HttpContext http, TimeClockReceiver receiver, IOptions<TimeOptions> options, CancellationToken ct) =>
        {
            var device = await AuthorizeAsync(http, receiver, options.Value.TimeClock, ct);
            return device is null ? Forbidden() : Text("OK");
        });
    }

    /// <summary>Nhận diện máy theo SN, kiểm trạng thái/IP rồi đặt phiên công ty của máy (người thao tác = mã máy) cho các lệnh ghi.</summary>
    private static async Task<TimeClockIdentity?> AuthorizeAsync(HttpContext http, TimeClockReceiver receiver, TimeClockOptions options, CancellationToken ct)
    {
        var device = await receiver.IdentifyAsync(http.Request.Query["SN"].ToString(), Remote(http, options), ct);
        if (device is null || !device.Active || !device.AddressAllowed) return null;
        http.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(EmsClaimTypes.Subject, device.DeviceId.ToString()),
            new Claim(EmsClaimTypes.CompanyId, device.CompanyId.ToString()),
            new Claim(EmsClaimTypes.LoginName, $"time-clock:{http.Request.Query["SN"]}"),
        ], "TimeClock"));
        return device;
    }

    private static Task<int> OffsetHoursAsync(HttpContext http, TimeClockIdentity device)
    {
        var db = http.RequestServices.GetRequiredService<ITimeDbContext>();
        return Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync(
            db.TimeClockDevices.Where(d => d.Id == device.DeviceId).Select(d => d.TimeZoneOffsetMinutes / 60));
    }

    private static IPAddress? Remote(HttpContext http, TimeClockOptions options)
    {
        if (options.TrustForwardedFor && http.Request.Headers["X-Forwarded-For"].ToString() is { Length: > 0 } forwarded
                                      && IPAddress.TryParse(forwarded.Split(',').Last().Trim(), out var ip))
            return ip;
        return http.Connection.RemoteIpAddress;
    }

    private static string? Info(HttpRequest request)
    {
        var parts = new[] { "pushver", "language", "DeviceType", "INFO" }.Select(k => request.Query[k].ToString()).Where(v => v.Length > 0).ToList();
        return parts.Count == 0 ? null : string.Join(" | ", parts);
    }

    private static bool TryMode(string? value, out TimeClockDeviceConnectionMode? mode, out Ems.SharedKernel.Results.Error error)
    {
        mode = null;
        error = Ems.SharedKernel.Results.Error.None;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (Enum.TryParse<TimeClockDeviceConnectionMode>(value.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
        {
            mode = parsed;
            return true;
        }
        error = Ems.SharedKernel.Results.Error.Validation("connectionMode", "Cách kết nối là Pull (EMS kết nối máy qua IP) hoặc Push (máy tự đẩy).");
        return false;
    }

    private static IResult Text(string body) => Results.Text(body, "text/plain", Encoding.UTF8);

    private static IResult Forbidden() => Results.Text("Device not registered or not allowed", "text/plain", Encoding.UTF8, StatusCodes.Status403Forbidden);
}

/// <summary>Worker: tải lượt từ các máy kết nối qua IP của từng công ty (chốt 2026-11-23); lỗi một máy ghi vào máy đó, không dừng máy khác.</summary>
internal sealed class TimeClockPullJob(
    IOrganizationModuleApi organization,
    IServiceScopeFactory scopes,
    IOptions<TimeOptions> options,
    ILogger<TimeClockPullJob> logger) : IScheduledJob
{
    public string Name => "TIME.TimeClockPull";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.TimeClock.PullIntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.TimeClock.PullEnabled) return;
        foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
            var created = await scope.ServiceProvider.GetRequiredService<TimeClockPuller>().PullAllAsync(cancellationToken);
            if (created > 0) logger.LogInformation("Đã nhận {Count} lượt mới từ máy chấm công của công ty {CompanyId}.", created, companyId);
        }
    }
}

/// <summary>Worker: cảnh báo máy chấm công mất kết nối (từng công ty một scope).</summary>
internal sealed class TimeClockMonitorJob(
    IOrganizationModuleApi organization,
    IServiceScopeFactory scopes,
    IOptions<TimeOptions> options,
    ILogger<TimeClockMonitorJob> logger) : IScheduledJob
{
    public string Name => "TIME.TimeClockMonitor";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.TimeClock.MonitorIntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.TimeClock.MonitorEnabled || string.IsNullOrWhiteSpace(options.Value.TimeClock.AlertRoleCode)) return;
        foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
            var sent = await scope.ServiceProvider.GetRequiredService<TimeClockMonitor>().RunAsync(cancellationToken);
            if (sent > 0) logger.LogInformation("Đã gửi {Count} cảnh báo máy chấm công mất kết nối cho công ty {CompanyId}.", sent, companyId);
        }
    }
}
