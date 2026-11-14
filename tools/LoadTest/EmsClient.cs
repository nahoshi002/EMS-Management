using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ems.Tools.LoadTest;

/// <summary>Kết quả một lời gọi API: mã HTTP, ETag, thân JSON (null nếu không có), thời gian đáp ứng.</summary>
public sealed record ApiResult(int Status, string? ETag, JsonNode? Body, string Raw, TimeSpan Elapsed)
{
    public bool Ok => Status is >= 200 and < 300;

    public JsonNode Json => Body ?? throw new InvalidOperationException($"HTTP {Status}: thân rỗng");

    /// <summary>Ném lỗi kèm nội dung máy chủ khi không thành công (dùng khi sinh dữ liệu).</summary>
    public ApiResult EnsureOk(string what)
    {
        if (!Ok) throw new InvalidOperationException($"{what}: HTTP {Status} {Raw[..Math.Min(Raw.Length, 400)]}");
        return this;
    }
}

/// <summary>Máy khách HTTP mỏng cho API EMS (/api/v1), dùng chung một HttpClient (giữ kết nối) cho mọi người dùng ảo.</summary>
public sealed class EmsClient(HttpClient http, string baseUrl)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string BaseUrl { get; } = baseUrl.TrimEnd('/');

    public async Task<string> TokenAsync(string companyCode, string loginName)
    {
        var r = await SendAsync(HttpMethod.Post, "/Auth/Dev-Token", null, new { companyCode, loginName });
        r.EnsureOk($"Dev-Token {loginName}");
        return r.Json["accessToken"]!.GetValue<string>();
    }

    public Task<ApiResult> GetAsync(string path, string? token) => SendAsync(HttpMethod.Get, path, token, null);

    public Task<ApiResult> PostAsync(string path, string? token, object? body = null, string? ifMatch = null) =>
        SendAsync(HttpMethod.Post, path, token, body, ifMatch);

    public Task<ApiResult> PutAsync(string path, string? token, object? body) => SendAsync(HttpMethod.Put, path, token, body);

    public async Task<ApiResult> SendAsync(HttpMethod method, string path, string? token, object? body, string? ifMatch = null,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(method, BaseUrl + "/api/v1" + path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (ifMatch is not null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        return await SendRequestAsync(request, cancellationToken);
    }

    /// <summary>multipart/form-data (tệp văn bản): trường văn bản + một tệp "file".</summary>
    public async Task<ApiResult> PostFormAsync(string path, string token, IReadOnlyDictionary<string, string?> fields, string fileName, byte[] content,
        string contentType = "application/pdf")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/api/v1" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var form = new MultipartFormDataContent();
        foreach (var (k, v) in fields.Where(f => f.Value is not null)) form.Add(new StringContent(v!), k);
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        request.Content = form;
        return await SendRequestAsync(request, CancellationToken.None);
    }

    private async Task<ApiResult> SendRequestAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            watch.Stop();
            JsonNode? node = null;
            var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
            if (raw.Length > 0 && mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
            {
                try { node = JsonNode.Parse(raw); } catch (JsonException) { /* thân không phải JSON */ }
            }
            return new ApiResult((int)response.StatusCode, response.Headers.ETag?.Tag, node, raw, watch.Elapsed);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            watch.Stop();
            return new ApiResult(0, null, null, ex.Message, watch.Elapsed); // lỗi kết nối / quá thời gian
        }
    }

    public static HttpClient CreateHttpClient(int maxConnections) =>
        new(new SocketsHttpHandler
        {
            MaxConnectionsPerServer = maxConnections,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
        })
        { Timeout = TimeSpan.FromSeconds(60) };
}

public static class JsonNodeExtensions
{
    public static string Str(this JsonNode node, string name) => node[name]?.GetValue<string>() ?? throw new InvalidOperationException($"Thiếu '{name}'");

    public static Guid Id(this JsonNode node, string name = "id") => Guid.Parse(node.Str(name));

    /// <summary>Mảng JSON hoặc trang { items: [...] } → danh sách phần tử.</summary>
    public static IReadOnlyList<JsonNode> Items(this JsonNode? node) =>
        node switch
        {
            JsonArray a => a.Where(x => x is not null).Select(x => x!).ToList(),
            JsonObject o when o["items"] is JsonArray a => a.Where(x => x is not null).Select(x => x!).ToList(),
            _ => [],
        };

    public static string Quote(this string rowVersion) => $"\"{rowVersion}\"";
}
