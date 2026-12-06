using System.Globalization;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.TimeAttendance.Application.MobilePunches;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Ems.Modules.TimeAttendance.Infrastructure;

public sealed record GiveConsentRequest(string TextVersion, string? DeviceInfo);

public sealed record WithdrawConsentRequest(string? DeviceInfo);

public sealed record FaceChallengeRequest(string Purpose);

public sealed record DecideFaceProfileRequest(string? Note);

/// <summary>Chấm công kèm kiểm tra khuôn mặt (bước 5 – chủ dự án chốt 2026-12-06; ADR-0014).</summary>
internal static class FacePunchEndpoints
{
    private const long MaxRequest = 3 * FacePunchSettings.MaxImageBytes + 64 * 1024;

    public static void Map(IEndpointRouteBuilder api)
    {
        var face = api.MapResource("Face_Profile", "TIME");
        face.MapGet("/Mine", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new GetMyFaceStatusQuery(), ct)).ToOk(http))
            .Produces<MyFaceStatusDto>()
            .WithSummary("Chấm công khuôn mặt của tôi: chức năng có bật không, đã đồng ý chưa, trạng thái mẫu khuôn mặt");
        face.MapPost("/Consent", async (GiveConsentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GiveBiometricConsentCommand(b.TextVersion, b.DeviceInfo), ct)).ToOk(http))
            .Produces<MyFaceStatusDto>()
            .WithSummary("Đồng ý xử lý dữ liệu khuôn mặt (NĐ 13/2023) – ghi nhật ký đồng ý, chỉ thêm");
        face.MapPost("/Consent/Withdraw", async (WithdrawConsentRequest? b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new WithdrawBiometricConsentCommand(b?.DeviceInfo), ct)).ToOk(http))
            .Produces<MyFaceStatusDto>()
            .WithSummary("Rút đồng ý: thu hồi mẫu khuôn mặt đang dùng/chờ duyệt");
        face.MapPost("/Challenge", async (FaceChallengeRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!Enum.TryParse<FaceChallengePurpose>(b.Purpose, ignoreCase: false, out var purpose) || !Enum.IsDefined(purpose))
                    return ProblemFactory.ToResult(http, Error.Validation("purpose", Texts.T("Mục đích thử thách: Enroll hoặc Punch.")));
                return (await sender.Send(new IssueFaceChallengeCommand(purpose), ct)).ToOk(http);
            })
            .Produces<FaceChallengeView>()
            .WithSummary("Mã thử thách quay đầu dùng một lần (60 giây): hướng Left/Right – app hướng dẫn quay đầu rồi chụp");
        face.MapPost("/Enroll", async (HttpRequest request, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!request.HasFormContentType) return ProblemFactory.ToResult(http, FaceErrors.EnrollImages); // thân không phải multipart → 400
                var form = await request.ReadFormAsync(ct);
                var images = await ImagesAsync(form, ["front", "turn", "front2"], ct);
                if (images is null) return ProblemFactory.ToResult(http, FaceErrors.EnrollImages);
                return (await sender.Send(new EnrollFaceCommand(form["nonce"].ToString(), images[0], images[1], images[2]), ct)).ToOk(http);
            })
            .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequest))
            .Produces<MyFaceStatusDto>()
            .WithSummary("Đăng ký mẫu khuôn mặt (multipart: nonce, front, turn, front2 – JPEG/PNG ≤ 4 MB mỗi ảnh) – chờ người có quyền duyệt");

        face.MapGet("/", async ([FromQuery(Name = "Status")] EmployeeFaceProfileStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListFaceProfilesQuery(status), ct)).ToOk(http))
            .Produces<IReadOnlyList<FaceProfileListItemDto>>()
            .WithSummary("Mẫu khuôn mặt của nhân viên trong phạm vi (TIME.Face.Manage)");
        foreach (var (route, decision, summary) in new[]
                 {
                     ("Approve", FaceProfileDecision.Approve, "Duyệt mẫu chờ duyệt (If-Match) – mẫu đang dùng trước đó bị thu hồi"),
                     ("Reject", FaceProfileDecision.Reject, "Từ chối mẫu chờ duyệt (If-Match, bắt buộc lý do)"),
                     ("Revoke", FaceProfileDecision.Revoke, "Thu hồi mẫu (If-Match, bắt buộc lý do) – lần chấm sau là 'chưa đăng ký mặt'"),
                 })
        {
            face.MapPost($"/{{id:guid}}/{route}", (Guid id, DecideFaceProfileRequest? b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new DecideFaceProfileCommand(id, v, decision, b?.Note), ct))
                .Produces<FaceProfileListItemDto>()
                .WithSummary(summary);
        }
        face.MapGet("/{id:guid}/Photo", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                await FileAsync(http, await sender.Send(new GetFaceProfilePhotoQuery(id), ct)))
            .WithSummary("Ảnh mẫu nhìn thẳng (TIME.Face.Manage) – mỗi lần xem ghi nhật ký");

        var punches = api.MapResource("Mobile_Punch", "TIME");
        punches.MapPost("/With_Face", async (HttpRequest request, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!request.HasFormContentType) return ProblemFactory.ToResult(http, FaceErrors.FaceRequired); // thân không phải multipart → 400
                var form = await request.ReadFormAsync(ct);
                var images = await ImagesAsync(form, ["front"], ct);
                var turn = (await ImagesAsync(form, ["turn"], ct))?[0];
                if (images is null) return ProblemFactory.ToResult(http, FaceErrors.FaceRequired);
                var command = new RecordMobilePunchCommand(form["clientEventId"].ToString(), Date(form["clientTime"]), Decimal(form["latitude"]),
                    Decimal(form["longitude"]), Int(form["accuracyMeters"]), bool.TryParse(form["isMocked"], out var mocked) && mocked,
                    NullIfEmpty(form["deviceInfo"]), new FacePunchInput(NullIfEmpty(form["nonce"]), images[0], turn));
                return (await sender.Send(command, ct)).ToOk(http);
            })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequest))
            .Produces<MobilePunchViewDto>()
            .WithSummary("Chấm công kèm ảnh khuôn mặt (multipart: clientEventId, clientTime, latitude, longitude, accuracyMeters, isMocked, deviceInfo, nonce, front, turn) – " +
                         "không khớp/chưa đăng ký/không qua thử thách → chờ duyệt (không chặn); chỉ lưu ảnh của lượt chờ duyệt");
        punches.MapGet("/{id:guid}/Selfie", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                await FileAsync(http, await sender.Send(new GetMobilePunchSelfieQuery(id), ct)))
            .WithSummary("Ảnh chụp lúc chấm của lượt chờ duyệt (TIME.Face.ViewSelfie, trong phạm vi duyệt) – mỗi lần xem ghi nhật ký");
    }

    /// <summary>Đọc các ảnh theo tên trường; thiếu/rỗng/quá cỡ → null.</summary>
    private static async Task<byte[][]?> ImagesAsync(IFormCollection form, string[] names, CancellationToken ct)
    {
        var result = new byte[names.Length][];
        for (var i = 0; i < names.Length; i++)
        {
            var file = form.Files.GetFile(names[i]);
            if (file is null || file.Length == 0 || file.Length > FacePunchSettings.MaxImageBytes) return null;
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            result[i] = buffer.ToArray();
        }
        return result;
    }

    private static async Task<IResult> FileAsync(HttpContext http, Result<FaceImageFile> result)
    {
        if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
        http.Response.Headers.CacheControl = "no-store"; // dữ liệu sinh trắc: không lưu đệm
        await Task.CompletedTask;
        return Results.Stream(result.Value.Content, result.Value.ContentType);
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static decimal? Decimal(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    private static int? Int(string? value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : null;

    private static DateTimeOffset? Date(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;
}
