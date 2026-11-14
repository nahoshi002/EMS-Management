using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Communication.Application.Push;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Infrastructure.Sending;

// Thông báo đẩy (KT-05 / GĐ 7, chốt 2026-11-14): File (giả lập), Expo Push API. Nội dung chỉ là câu chung (không dữ liệu nghiệp vụ).

/// <summary>Giả lập: ghi mỗi lượt đẩy ra một tệp .json (thử nghiệm, không gửi thật).</summary>
internal sealed class FilePushProvider : IPushProvider
{
    public string Mode => "File";

    public async Task<IReadOnlyList<PushTicket>> SendAsync(IReadOnlyList<PushMessage> messages, PushOptions options, CancellationToken cancellationToken)
    {
        var directory = string.IsNullOrWhiteSpace(options.FileDirectory) ? Path.Combine(Path.GetTempPath(), "ems-push-outbox") : options.FileDirectory;
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, $"push-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.json"),
            JsonSerializer.Serialize(messages, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), Encoding.UTF8, cancellationToken);
        return messages.Select(_ => new PushTicket(true, null)).ToList();
    }
}

/// <summary>Expo Push API: tối đa 100 tin mỗi yêu cầu; vé lỗi "DeviceNotRegistered" = gỡ app/token hết hiệu lực.</summary>
internal sealed class ExpoPushProvider(IHttpClientFactory http) : IPushProvider
{
    private const int ChunkSize = 100;

    public string Mode => "Expo";

    public async Task<IReadOnlyList<PushTicket>> SendAsync(IReadOnlyList<PushMessage> messages, PushOptions options, CancellationToken cancellationToken)
    {
        var tickets = new List<PushTicket>();
        foreach (var chunk in messages.Chunk(ChunkSize))
        {
            var payload = JsonSerializer.Serialize(chunk.Select(m => new
            {
                to = m.Token, title = m.Title, body = m.Body, badge = m.Badge, sound = "default", priority = "high",
                data = new { kind = "notifications" },
            }));
            using var request = new HttpRequestMessage(HttpMethod.Post, options.ExpoUrl) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (!string.IsNullOrWhiteSpace(options.AccessToken)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);
            using var response = await http.CreateClient("push").SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                tickets.AddRange(chunk.Select(_ => new PushTicket(false, $"HTTP {(int)response.StatusCode}: {(text.Length > 300 ? text[..300] : text)}")));
                continue;
            }
            tickets.AddRange(ExpoPushResponse.Parse(text, chunk.Length));
        }
        return tickets;
    }
}

/// <summary>Đọc phản hồi Expo Push API.</summary>
public static class ExpoPushResponse
{
    /// <summary>Phản hồi { data: [ { status: "ok", id } | { status: "error", message, details: { error } } ] } theo thứ tự tin gửi.</summary>
    public static IReadOnlyList<PushTicket> Parse(string json, int count)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new List<PushTicket>();
        if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            foreach (var item in data.EnumerateArray())
            {
                var ok = item.TryGetProperty("status", out var s) && s.GetString() == "ok";
                if (ok)
                {
                    result.Add(new PushTicket(true, null));
                    continue;
                }
                var message = item.TryGetProperty("message", out var m) ? m.GetString() : "Expo báo lỗi.";
                var code = item.TryGetProperty("details", out var d) && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("error", out var e) ? e.GetString() : null;
                result.Add(new PushTicket(false, code is null ? message : $"{code}: {message}", code == "DeviceNotRegistered"));
            }
        while (result.Count < count) result.Add(new PushTicket(false, "Expo không trả vé cho tin này."));
        return result;
    }
}

/// <summary>Worker: đẩy thông báo mới lên app (từng công ty một scope). Chu kỳ theo Push:IntervalSeconds (mặc định 60 giây).</summary>
internal sealed class PushDispatchJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, IOptions<PushOptions> options,
    ILogger<PushDispatchJob> logger) : IScheduledJob
{
    public string Name => "EML.PushDispatch";

    public TimeSpan Interval => TimeSpan.FromSeconds(Math.Max(15, options.Value.IntervalSeconds));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return;
        foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
            var sent = await scope.ServiceProvider.GetRequiredService<PushDispatcher>().RunAsync(1000, cancellationToken);
            if (sent > 0) logger.LogInformation("Đã đẩy thông báo tới {Count} điện thoại cho công ty {CompanyId}.", sent, companyId);
        }
    }
}
