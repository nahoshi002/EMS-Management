using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.TimeAttendance.Application.MobilePunches;
using Ems.Modules.TimeAttendance.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Ems.Modules.TimeAttendance.Infrastructure;

/// <summary>Chấm công bằng app di động (KT-05 / GĐ 7, chốt 2026-11-14): vùng chấm công GPS, lượt chấm, duyệt lượt ngoài vùng.</summary>
internal static class MobilePunchEndpoints
{
    private const string Prefix = ModuleExtensions.ApiPrefix;

    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapResource("Map_Config", "TIME").MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.MobilePunches.GetMapConfigQuery(), ct)).ToOk(http))
            .Produces<Application.MobilePunches.MapConfigDto>()
            .WithSummary("Cấu hình Google Maps cho web/app (khóa trình duyệt; trống = chưa bật bản đồ)");

        var zones = api.MapResource("Attendance_Geofence", "TIME");
        zones.MapGet("/", async ([FromQuery(Name = "Include_Inactive")] bool? includeInactive, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListGeofencesQuery(includeInactive == true), ct)).ToOk(http))
            .WithSummary("Vùng chấm công bằng điện thoại (mặc định chỉ vùng đang dùng)");
        zones.MapGet("/Mine", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMyGeofencesQuery(), ct)).ToOk(http))
            .Produces<IReadOnlyList<MyGeofenceDto>>()
            .WithSummary("Vùng chấm công đang dùng cho bản đồ trên app (tâm, bán kính) – cùng quyền chấm công bằng điện thoại");
        zones.MapPost("/", async (SaveGeofenceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateGeofenceCommand(b.Code, b.Name, b.Latitude, b.Longitude, b.RadiusMeters, b.DepartmentId), ct))
                .ToCreated(http, x => $"{Prefix}/Attendance_Geofence/{x.Id}"))
            .WithSummary("Tạo vùng: toạ độ tâm, bán kính mét (mặc định 200)");
        zones.MapPatch("/{id:guid}", (Guid id, SaveGeofenceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateGeofenceCommand(id, v, b.Name, b.Latitude, b.Longitude, b.RadiusMeters, b.DepartmentId), ct))
            .WithSummary("Sửa vùng (If-Match) – không đổi mã");
        zones.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetGeofenceActiveCommand(id, v, false), ct))
            .WithSummary("Ngừng vùng (If-Match)");
        zones.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetGeofenceActiveCommand(id, v, true), ct))
            .WithSummary("Dùng lại vùng (If-Match)");

        var punches = api.MapResource("Mobile_Punch", "TIME");
        punches.MapPost("/", async (MobilePunchRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new RecordMobilePunchCommand(b.ClientEventId, b.ClientTime, b.Latitude, b.Longitude, b.AccuracyMeters, b.IsMocked,
                    b.DeviceInfo), ct)).ToOk(http))
            .WithSummary("Chấm công trên app: trong vùng → Accepted (tạo lượt gốc), ngoài vùng/vị trí giả/không vị trí → Pending_Review; gửi lại cùng mã trả lượt cũ");
        punches.MapGet("/Mine", async ([FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to, ISender sender, HttpContext http,
                CancellationToken ct) => (await sender.Send(new ListMyMobilePunchesQuery(from, to), ct)).ToOk(http))
            .WithSummary("Lượt chấm điện thoại của tôi (mặc định 7 ngày gần nhất)");
        punches.MapGet("/", async ([FromQuery(Name = "Pending_Only")] bool? pendingOnly, [FromQuery(Name = "From")] DateOnly? from,
                [FromQuery(Name = "To")] DateOnly? to, [FromQuery(Name = "Employee_ID")] Guid? employeeId, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMobilePunchesQuery(pendingOnly == true, from, to, employeeId), ct)).ToOk(http))
            .WithSummary("Lượt chấm điện thoại trong phạm vi; Pending_Only=true: mọi lượt chờ duyệt");
        punches.MapPost("/{id:guid}/Approve", (Guid id, ReviewMobilePunchRequest? b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ReviewMobilePunchCommand(id, v, true, b?.Note), ct))
            .WithSummary("Chấp nhận lượt ngoài vùng (If-Match) → tạo lượt gốc với thời điểm nhận ban đầu");
        punches.MapPost("/{id:guid}/Reject", (Guid id, ReviewMobilePunchRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ReviewMobilePunchCommand(id, v, false, b.Note), ct))
            .WithSummary("Loại lượt (If-Match, bắt buộc lý do) – không tính công");
    }
}
