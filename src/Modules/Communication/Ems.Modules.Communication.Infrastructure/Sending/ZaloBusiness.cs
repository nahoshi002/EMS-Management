using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Infrastructure.Sending;

/// <summary>
/// Gọi Zalo OpenAPI / ZBS (tài liệu developers.zalo.me, đối chiếu 2026-11-23): danh sách mẫu (template/all, tối đa 100 mỗi trang), chi tiết mẫu
/// (template/info/v2), mẫu tin Tư vấn "request_user_info" (oa/message/cs). Phản hồi error ≠ 0 → <see cref="ZaloApiException"/>.
/// </summary>
internal sealed class ZaloOpenApiClient(IHttpClientFactory http, IOptions<ChannelOptions> options) : IZaloOpenApi
{
    public const string DefaultBusinessUrl = "https://business.openapi.zalo.me";

    private string Business => (string.IsNullOrWhiteSpace(options.Value.Zalo.BusinessApiUrl) ? DefaultBusinessUrl : options.Value.Zalo.BusinessApiUrl).TrimEnd('/');

    public async Task<IReadOnlyList<ZaloTemplateSummary>> ListTemplatesAsync(string accessToken, CancellationToken cancellationToken)
    {
        var all = new List<ZaloTemplateSummary>();
        for (var offset = 0; offset < 2000; offset += 100)
        {
            using var json = await GetAsync($"{Business}/template/all?offset={offset}&limit=100", accessToken, cancellationToken);
            var data = json.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array ? d : default;
            if (data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0) break;
            foreach (var t in data.EnumerateArray())
                all.Add(new ZaloTemplateSummary(Str(t, "templateId") ?? "", Str(t, "templateName") ?? "", Str(t, "status")));
            var total = json.RootElement.TryGetProperty("metadata", out var m) && m.TryGetProperty("total", out var tt) && tt.TryGetInt32(out var n) ? n : 0;
            if (all.Count >= total || data.GetArrayLength() < 100) break;
        }
        return all.Where(t => t.Id.Length > 0).ToList();
    }

    public async Task<ZaloTemplateDetail> GetTemplateAsync(string accessToken, string templateId, CancellationToken cancellationToken)
    {
        using var json = await GetAsync($"{Business}/template/info/v2?template_id={Uri.EscapeDataString(templateId)}", accessToken, cancellationToken);
        var d = json.RootElement.GetProperty("data");
        var parameters = d.TryGetProperty("listParams", out var ps) && ps.ValueKind == JsonValueKind.Array
            ? ps.EnumerateArray().Select(p => new ZaloTemplateParam(Str(p, "name") ?? "", p.TryGetProperty("require", out var r) && r.ValueKind == JsonValueKind.True,
                p.TryGetProperty("maxLength", out var ml) && ml.TryGetInt32(out var max) ? max : null, Str(p, "type"))).Where(p => p.Name.Length > 0).ToList()
            : [];
        var price = Str(d, "price_sdt") ?? Str(d, "price");
        return new ZaloTemplateDetail(Str(d, "templateId") ?? templateId, Str(d, "templateName") ?? templateId, Str(d, "status"), Str(d, "templateTag"),
            decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out var p1) ? p1 : null, parameters, Str(d, "previewUrl"));
    }

    public async Task RequestUserInfoAsync(string accessToken, string userId, string title, string subtitle, string imageUrl, CancellationToken cancellationToken)
    {
        var url = string.IsNullOrWhiteSpace(options.Value.Zalo.Url) ? ZaloOaProvider.DefaultUrl : options.Value.Zalo.Url;
        var payload = JsonSerializer.Serialize(new
        {
            recipient = new { user_id = userId },
            message = new
            {
                attachment = new
                {
                    type = "template",
                    payload = new { template_type = "request_user_info", elements = new[] { new { title, subtitle, image_url = imageUrl } } },
                },
            },
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        using var json = await SendAsync(request, accessToken, cancellationToken);
    }

    private Task<JsonDocument> GetAsync(string url, string accessToken, CancellationToken cancellationToken) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Get, url), accessToken, cancellationToken);

    private async Task<JsonDocument> SendAsync(HttpRequestMessage request, string accessToken, CancellationToken cancellationToken)
    {
        using (request)
        {
            request.Headers.TryAddWithoutValidation("access_token", accessToken);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            HttpResponseMessage response;
            try
            {
                response = await http.CreateClient("channels").SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new ZaloApiException(0, $"Không gọi được Zalo: {ex.Message}", transient: true);
            }
            using (response)
            {
                var text = await response.Content.ReadAsStringAsync(cancellationToken);
                if (!response.IsSuccessStatusCode)
                    throw new ZaloApiException(0, $"Zalo trả HTTP {(int)response.StatusCode}.", transient: (int)response.StatusCode >= 500);
                JsonDocument json;
                try
                {
                    json = JsonDocument.Parse(text);
                }
                catch (JsonException)
                {
                    throw new ZaloApiException(0, "Phản hồi Zalo không hợp lệ.", transient: true);
                }
                var code = json.RootElement.TryGetProperty("error", out var e) && e.TryGetInt32(out var c) ? c : 0;
                if (code == 0) return json;
                var message = Str(json.RootElement, "message");
                json.Dispose();
                throw new ZaloApiException(code, ZaloErrorText.Describe(code, message), ZaloErrorText.IsTransient(code));
            }
        }
    }

    internal static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;
}

/// <summary>
/// Tin mẫu ZBS qua số điện thoại (POST business.openapi.zalo.me/message/template – tính phí; số phải gắn tài khoản Zalo). Tham số điền từ biến đã lưu
/// với tin theo cách điền của mẫu; tracking_id = mã tin EMS để đối soát. -124 (token) → làm mới và gửi lại một lần; lỗi tạm thời (-100, -133 ban đêm,
/// hết hạn mức ngày -144/-147, HTTP 5xx) → thử lại sau; còn lại không thử lại.
/// </summary>
internal sealed class ZaloTemplateProvider(IHttpClientFactory http, ZaloTokenProvider tokens, ICommunicationDbContext db, TimeProvider clock) : IChannelProvider
{
    public const string DefaultUrl = "https://business.openapi.zalo.me/message/template";

    public ChannelMessageChannel Channel => ChannelMessageChannel.Zalo_Template;

    public string Mode => "Http";

    public async Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken)
    {
        var template = message.ZaloTemplateId is { } id ? await db.ZaloTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken) : null;
        if (template is null || !template.IsUsable)
            return new ChannelSendResult(false, null, "Mẫu ZBS không còn dùng được (chưa duyệt, đã gỡ hoặc thiếu cách điền tham số).", Permanent: true);
        var data = template.Render(ZaloTemplateVariables.For(message, clock));
        if (data.IsFailure) return new ChannelSendResult(false, null, data.Error.Message, Permanent: true);

        var token = await tokens.GetAccessTokenAsync(forceRefresh: false, cancellationToken);
        if (token.IsFailure) return new ChannelSendResult(false, null, token.Error.Message);
        var (result, code) = await SendOnceAsync(message, template.ZaloId, data.Value, options, token.Value, cancellationToken);
        if (code != -124) return result;
        var renewed = await tokens.GetAccessTokenAsync(forceRefresh: true, cancellationToken);
        if (renewed.IsFailure || renewed.Value == token.Value) return result with { Permanent = false };
        return (await SendOnceAsync(message, template.ZaloId, data.Value, options, renewed.Value, cancellationToken)).Result;
    }

    private async Task<(ChannelSendResult Result, int? Code)> SendOnceAsync(ChannelMessage message, string templateId, IReadOnlyDictionary<string, string> data,
        ChannelProviderOptions options, string accessToken, CancellationToken cancellationToken)
    {
        var url = string.IsNullOrWhiteSpace(options.TemplateUrl) ? DefaultUrl : options.TemplateUrl;
        var payload = JsonSerializer.Serialize(new { phone = message.Address, template_id = templateId, template_data = data, tracking_id = message.Id.ToString("N") });
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("access_token", accessToken);
        using var response = await http.CreateClient("channels").SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            return (new ChannelSendResult(false, null, $"HTTP {(int)response.StatusCode}", Permanent: (int)response.StatusCode is >= 400 and < 500 and not 408 and not 429),
                null);
        try
        {
            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            var error = root.TryGetProperty("error", out var e) && e.TryGetInt32(out var c) ? c : 0;
            if (error == 0)
                return (new ChannelSendResult(true, root.TryGetProperty("data", out var d) ? ZaloOpenApiClient.Str(d, "msg_id") : null, null), 0);
            return (new ChannelSendResult(false, null, ZaloErrorText.Describe(error, ZaloOpenApiClient.Str(root, "message")), Permanent: !ZaloErrorText.IsTransient(error)),
                error);
        }
        catch (JsonException)
        {
            return (new ChannelSendResult(false, null, "Phản hồi Zalo không hợp lệ."), null);
        }
    }
}

/// <summary>Biến điền mẫu ZBS của một tin: biến lưu kèm tin (Contact_Name, Customer_Name, Message) + {{Today}} (ngày giờ Việt Nam, dd/MM/yyyy).</summary>
internal static class ZaloTemplateVariables
{
    public static IReadOnlyDictionary<string, string> For(ChannelMessage message, TimeProvider clock)
    {
        var values = string.IsNullOrWhiteSpace(message.Variables)
            ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(message.Variables) ?? [];
        values.TryAdd("Message", message.Body);
        values["Today"] = Ems.SharedKernel.Time.EmsTime.GetLocalToday(clock).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return values;
    }
}

/// <summary>Worker: người dùng Zalo chia sẻ thông tin → chuyển cho phân hệ đăng ký <see cref="IZaloUserInfoListener"/> (CRM gắn người liên hệ trùng số).</summary>
internal sealed class ZaloUserInfoSharedHandler(IEnumerable<IZaloUserInfoListener> listeners) : IOutboxMessageHandler
{
    public string EventType => nameof(ZaloUserInfoSharedEvent);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<ZaloUserInfoSharedEvent>();
        if (data is null) return OutboxHandleResult.Failed;
        foreach (var listener in listeners)
            await listener.OnInfoSharedAsync(new ZaloUserInfoShared(data.UserId, data.Name, data.Phone, data.SharedAt), cancellationToken);
        return OutboxHandleResult.Done;
    }
}

/// <summary>Kiểm chữ ký webhook Zalo: X-ZEvent-Signature = "mac=" + sha256_hex(appId + data + timeStamp + OAsecretKey), data = thân JSON nguyên văn.</summary>
public static class ZaloWebhookSignature
{
    public static string Compute(string appId, string body, string timestamp, string oaSecretKey) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(appId + body + timestamp + oaSecretKey)));

    public static bool Verify(string? header, string appId, string body, string timestamp, string oaSecretKey)
    {
        if (string.IsNullOrWhiteSpace(header)) return false;
        var value = header.Trim();
        var eq = value.IndexOf('=');
        if (eq >= 0 && value[..eq].Trim().Equals("mac", StringComparison.OrdinalIgnoreCase)) value = value[(eq + 1)..].Trim();
        var expected = Compute(appId, body, timestamp, oaSecretKey);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(value.ToLowerInvariant()), Encoding.ASCII.GetBytes(expected));
    }
}
