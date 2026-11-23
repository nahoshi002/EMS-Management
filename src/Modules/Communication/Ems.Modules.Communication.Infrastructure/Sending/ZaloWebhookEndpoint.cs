using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Communication.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Infrastructure.Sending;

/// <summary>
/// Webhook Zalo OA (tài liệu "Webhook" Zalo OA, đối chiếu 2026-11-23). Không có token: bằng chứng là chữ ký X-ZEvent-Signature
/// (mac = sha256(appId + thân JSON + timestamp + OA Secret Key)) và app_id phải trùng Channels:Zalo:AppId. Công ty = kết nối Zalo OA có OA ID của sự kiện
/// (lần đầu: nếu chỉ một kết nối đang hoạt động chưa có OA ID thì gán). Zalo đòi phản hồi 200 trong 2 giây và gửi lại khi lỗi → chỉ ghi CSDL, idempotent;
/// sự kiện không thuộc OA nào / không xử lý vẫn trả 200 để Zalo không vô hiệu webhook.
/// </summary>
internal static class ZaloWebhookEndpoint
{
    private const int MaxBodyBytes = 64 * 1024;

    public static async Task<IResult> HandleAsync(HttpContext http, IOptions<ChannelOptions> options, CommunicationDbContext db,
        ILogger<ZaloWebhookProcessor> logger, CancellationToken cancellationToken)
    {
        var settings = options.Value.Zalo;
        if (string.IsNullOrWhiteSpace(settings.WebhookSecretKey) || string.IsNullOrWhiteSpace(settings.AppId)) return Results.Unauthorized();
        if (http.Request.ContentLength is > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        string body;
        using (var reader = new StreamReader(http.Request.Body, Encoding.UTF8))
            body = await reader.ReadToEndAsync(cancellationToken);
        if (body.Length > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }
        using (json)
        {
            var root = json.RootElement;
            var appId = Str(root, "app_id") ?? "";
            var timestamp = Str(root, "timestamp") ?? "";
            if (appId != settings.AppId
                || !ZaloWebhookSignature.Verify(http.Request.Headers["X-ZEvent-Signature"], appId, body, timestamp, settings.WebhookSecretKey))
            {
                logger.LogWarning("Webhook Zalo: chữ ký hoặc app_id không hợp lệ.");
                return Results.Unauthorized();
            }

            var oaId = Str(root, "oa_id") ?? Nested(root, "recipient", "id");
            var (connection, unnamed) = await ConnectionForAsync(db, oaId, cancellationToken);
            if (connection is null)
            {
                logger.LogWarning("Webhook Zalo: không có kết nối Zalo OA nào khớp OA {OaId} – bỏ qua.", oaId);
                return Results.Ok();
            }
            // Đặt phiên công ty cho lần ghi (người thao tác = webhook Zalo).
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(EmsClaimTypes.Subject, Guid.Empty.ToString()),
                new Claim(EmsClaimTypes.CompanyId, connection.CompanyId.ToString()),
                new Claim(EmsClaimTypes.LoginName, "zalo-webhook"),
            ], "ZaloWebhook"));
            if (unnamed)
            {
                // Kết nối duy nhất chưa ghi OA ID (quản trị bỏ trống khi kết nối): ghi nhận OA ID theo sự kiện đã ký đúng.
                connection.SetOaId(oaId!);
                await db.SaveChangesAsync(cancellationToken);
            }
            var processor = http.RequestServices.GetRequiredService<ZaloWebhookProcessor>();
            await processor.HandleAsync(root, cancellationToken);
            return Results.Ok();
        }
    }

    private static async Task<(ZaloOAConnection? Connection, bool Unnamed)> ConnectionForAsync(CommunicationDbContext db, string? oaId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(oaId)) return (null, false);
        var connections = await db.ZaloOAConnections.IgnoreQueryFilters().Where(c => c.Status != ZaloOAConnectionStatus.Disconnected).ToListAsync(cancellationToken);
        if (connections.FirstOrDefault(c => c.OAId == oaId) is { } match) return (match, false);
        return connections.Count == 1 && string.IsNullOrWhiteSpace(connections[0].OAId) ? (connections[0], true) : (null, false);
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;

    private static string? Nested(JsonElement e, string obj, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(obj, out var o) ? Str(o, name) : null;
}
