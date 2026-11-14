using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Communication.Infrastructure.Sending;

// Nhà cung cấp kênh SMS / Zalo OA (chốt 2026-11-14): File (giả lập – ghi tệp), Http (SMS theo mẫu cấu hình; Zalo OA API v3). Khóa qua biến môi trường.

/// <summary>Giả lập: ghi tin ra tệp .txt trong thư mục cấu hình (thử nghiệm, không gửi thật).</summary>
internal sealed class FileChannelProvider(ChannelMessageChannel channel) : IChannelProvider
{
    public ChannelMessageChannel Channel => channel;

    public string Mode => "File";

    public async Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken)
    {
        var directory = string.IsNullOrWhiteSpace(options.FileDirectory) ? Path.Combine(Path.GetTempPath(), "ems-channel-outbox") : options.FileDirectory;
        Directory.CreateDirectory(directory);
        var id = $"{message.Channel}-{message.Id:N}";
        await File.WriteAllTextAsync(Path.Combine(directory, $"{id}.txt"),
            $"Channel: {message.Channel}\nTo: {message.Address}\nSource: {message.SourceType}/{message.SourceId}\n\n{message.Body}\n", Encoding.UTF8, cancellationToken);
        return new ChannelSendResult(true, id, null);
    }
}

/// <summary>SMS qua HTTP của nhà cung cấp (Viettel, VNPT, eSMS…): thân theo mẫu {phone}/{message}/{brandname}; 2xx = nhà cung cấp nhận.</summary>
internal sealed class HttpSmsProvider(IHttpClientFactory http) : IChannelProvider
{
    public ChannelMessageChannel Channel => ChannelMessageChannel.Sms;

    public string Mode => "Http";

    public async Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Url) || string.IsNullOrWhiteSpace(options.BodyTemplate))
            return new ChannelSendResult(false, null, "Thiếu Channels:Sms:Url hoặc BodyTemplate.", Permanent: false);
        static string J(string? v) => JsonSerializer.Serialize(v ?? "")[1..^1];
        var body = options.BodyTemplate.Replace("{phone}", J(message.Address)).Replace("{message}", J(message.Body)).Replace("{brandname}", J(options.Brandname));
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (!string.IsNullOrWhiteSpace(options.AuthHeader)) request.Headers.TryAddWithoutValidation(options.AuthHeader, options.AuthValue);
        using var response = await http.CreateClient("channels").SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return response.IsSuccessStatusCode
            ? new ChannelSendResult(true, text.Length > 200 ? text[..200] : text, null)
            : new ChannelSendResult(false, null, $"HTTP {(int)response.StatusCode}: {(text.Length > 300 ? text[..300] : text)}",
                Permanent: (int)response.StatusCode is >= 400 and < 500 and not 408 and not 429);
    }
}

/// <summary>Zalo OA – gửi tin tư vấn (API OA v3, header access_token). Phản hồi error ≠ 0 = lỗi của Zalo.</summary>
internal sealed class ZaloOaProvider(IHttpClientFactory http) : IChannelProvider
{
    public ChannelMessageChannel Channel => ChannelMessageChannel.Zalo;

    public string Mode => "Http";

    public async Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.AccessToken)) return new ChannelSendResult(false, null, "Thiếu Channels:Zalo:AccessToken (OA).");
        var url = string.IsNullOrWhiteSpace(options.Url) ? "https://openapi.zalo.me/v3.0/oa/message/cs" : options.Url;
        var payload = JsonSerializer.Serialize(new { recipient = new { user_id = message.Address }, message = new { text = message.Body } });
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("access_token", options.AccessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await http.CreateClient("channels").SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode) return new ChannelSendResult(false, null, $"HTTP {(int)response.StatusCode}: {text}");
        using var json = JsonDocument.Parse(text);
        var error = json.RootElement.TryGetProperty("error", out var e) && e.TryGetInt32(out var code) ? code : 0;
        if (error != 0)
            return new ChannelSendResult(false, null, $"Zalo error {error}: {(json.RootElement.TryGetProperty("message", out var m) ? m.GetString() : text)}");
        var id = json.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("message_id", out var mid) ? mid.GetString() : null;
        return new ChannelSendResult(true, id, null);
    }
}

/// <summary>Worker: gửi tin SMS/Zalo đến hạn mỗi phút (từng công ty một scope, tối đa 200 tin mỗi lượt).</summary>
internal sealed class ChannelDispatchJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, ILogger<ChannelDispatchJob> logger) : IScheduledJob
{
    public string Name => "EML.ChannelDispatch";

    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
            var sent = await scope.ServiceProvider.GetRequiredService<ChannelDispatcher>().RunAsync(200, cancellationToken);
            if (sent > 0) logger.LogInformation("Đã xử lý {Count} tin SMS/Zalo cho công ty {CompanyId}.", sent, companyId);
        }
    }
}
