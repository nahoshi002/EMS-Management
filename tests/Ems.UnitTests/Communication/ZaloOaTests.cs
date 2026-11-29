using System.Net;
using System.Text;
using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Communication.Infrastructure.Persistence;
using Ems.Modules.Communication.Infrastructure.Sending;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.Communication;

/// <summary>
/// Zalo OA theo tài liệu OpenAPI (đối chiếu 2026-11-23): refresh token dùng một lần – mỗi lần làm mới phải lưu ngay cặp token mới (mã hóa);
/// -216/-220 → làm mới rồi gửi lại một lần; -32/-200 thử lại sau; mã khác (vd -230 quá 7 ngày không tương tác) không thử lại.
/// </summary>
public sealed class ZaloOaTests : IDisposable
{
    private readonly FakeZalo _zalo = new();
    private readonly TestApp _app;

    public ZaloOaTests() => _app = NewApp(o => { o.Zalo.AppId = "1234567890"; o.Zalo.SecretKey = "app-secret"; });

    private TestApp NewApp(Action<ChannelOptions> configure) => new(configure: services =>
    {
        services.Configure<ChannelOptions>(o => { o.Zalo.Mode = "Http"; configure(o); });
        services.AddSingleton<IHttpClientFactory>(_zalo);
        services.AddSingleton<IZaloTokenProtector, ZaloTokenProtector>();
        services.AddScoped<IZaloOAuthClient, ZaloOAuthClient>();
        services.AddScoped<IChannelProvider, ZaloOaProvider>();
        services.AddScoped<IChannelProvider, ZaloTemplateProvider>();
    });

    [Fact]
    public async Task Connect_refreshes_immediately_stores_rotated_tokens_encrypted_and_sends_with_the_new_access_token()
    {
        var status = await _app.Send(new ConnectZaloOaCommand(" RT0 ", "4318xxxx"));
        Assert.True(status.IsSuccess, status.IsFailure ? status.Error.Message : null);
        Assert.Equal(("Active", "4318xxxx", true), (status.Value.Status, status.Value.OaId, status.Value.AppConfigured));
        Assert.Equal(_app.Clock.Now.AddSeconds(90_000), status.Value.AccessTokenExpiresAt);
        var refresh = Assert.Single(_zalo.Refreshes);
        Assert.Equal(("RT0", "1234567890", "refresh_token", "app-secret"), (refresh.RefreshToken, refresh.AppId, refresh.GrantType, refresh.SecretKey));

        var row = await Connection();
        Assert.DoesNotContain("AT1", row.AccessToken);   // lưu dạng mã hóa
        Assert.DoesNotContain("RT1", row.RefreshToken);
        var protector = await _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<IZaloTokenProtector>()));
        Assert.Equal(("AT1", "RT1"), (protector.Unprotect(row.AccessToken!), protector.Unprotect(row.RefreshToken!)));

        await Queue("123456789012", "Chào anh");
        await Dispatch();
        var sent = Assert.Single(_zalo.Sends);
        Assert.Equal("AT1", sent.AccessToken);
        Assert.Contains("\"user_id\":\"123456789012\"", sent.Body);
        var message = Assert.Single(await Messages());
        Assert.Equal((ChannelMessageStatus.Sent, "msg-1"), (message.Status, message.ProviderMessageId));
        Assert.Single(_zalo.Refreshes); // token còn hạn → không làm mới
    }

    [Fact]
    public async Task Expired_access_token_error_refreshes_with_the_persisted_rotated_refresh_token_and_retries_once()
    {
        await _app.Send(new ConnectZaloOaCommand("RT0", null));
        _zalo.SendReplies.Enqueue("""{"error":-216,"message":"Access token is invalid"}""");
        await Queue("123456789012", "Tin 1");
        await Dispatch();

        Assert.Equal(["RT0", "RT1"], _zalo.Refreshes.Select(r => r.RefreshToken)); // dùng refresh token MỚI đã lưu, không dùng lại RT0
        Assert.Equal(["AT1", "AT2"], _zalo.Sends.Select(s => s.AccessToken));
        Assert.Equal(ChannelMessageStatus.Sent, Assert.Single(await Messages()).Status);
    }

    [Fact]
    public async Task Zalo_errors_are_classified_transient_or_permanent_with_vietnamese_explanations()
    {
        await _app.Send(new ConnectZaloOaCommand("RT0", null));
        _zalo.SendReplies.Enqueue("""{"error":-230,"message":"User has not interacted with the OA in the past 7 days"}""");
        _zalo.SendReplies.Enqueue("""{"error":-32,"message":"Out of rate limit"}""");
        await Queue("111111111111", "A");
        await Queue("222222222222", "B");
        await Dispatch();

        var messages = await Messages();
        var permanent = messages.Single(m => m.Address == "111111111111");
        Assert.Equal(ChannelMessageStatus.Failed, permanent.Status); // không thử lại
        Assert.Contains("không tương tác với OA trong 7 ngày", permanent.LastError);
        var transient = messages.Single(m => m.Address == "222222222222");
        Assert.Equal((ChannelMessageStatus.Queued, 1), (transient.Status, transient.AttemptCount)); // thử lại sau
        Assert.Contains("Vượt hạn mức", transient.LastError);
    }

    [Fact]
    public async Task Rejected_refresh_token_requires_reconnecting_and_disconnect_clears_tokens()
    {
        _zalo.RejectRefresh = true;
        var connect = await _app.Send(new ConnectZaloOaCommand("RT-old", null));
        Assert.True(connect.IsFailure);
        Assert.Equal("ZALO_OA_REFRESH_REJECTED", connect.Error.Code);
        var status = (await _app.Send(new GetZaloOaStatusQuery())).Value;
        Assert.Equal("Reconnect_Required", status.Status);
        Assert.Contains("Invalid refresh token", status.LastError);

        await Queue("123456789012", "Tin");
        await Dispatch();
        Assert.Empty(_zalo.Sends);
        Assert.Contains("kết nối lại", Assert.Single(await Messages()).LastError);

        _zalo.RejectRefresh = false;
        Assert.True((await _app.Send(new ConnectZaloOaCommand("RT0", null))).IsSuccess);
        var off = (await _app.Send(new DisconnectZaloOaCommand())).Value;
        Assert.Equal("Disconnected", off.Status);
        var row = await Connection();
        Assert.Null(row.AccessToken);
        Assert.Null(row.RefreshToken);
    }

    [Fact]
    public async Task Worker_keeps_the_refresh_chain_alive_before_the_access_token_expires()
    {
        await _app.Send(new ConnectZaloOaCommand("RT0", null));
        Assert.False(await KeepAlive()); // còn ~25 giờ
        _app.Clock.Now = _app.Clock.Now.AddHours(24);
        Assert.True(await KeepAlive());  // còn < 2 giờ → làm mới
        Assert.Equal(["RT0", "RT1"], _zalo.Refreshes.Select(r => r.RefreshToken));
        var status = (await _app.Send(new GetZaloOaStatusQuery())).Value;
        Assert.Equal(_app.Clock.Now, status.LastRefreshedAt);
    }

    [Fact]
    public async Task Legacy_static_access_token_is_used_only_while_no_connection_exists()
    {
        using var legacy = NewApp(o => o.Zalo.AccessToken = "STATIC");
        var status = (await legacy.Send(new GetZaloOaStatusQuery())).Value;
        Assert.Equal((false, "Disconnected", true), (status.AppConfigured, status.Status, status.LegacyStaticToken));
        Assert.Equal(ZaloOaErrors.NotConfigured.Code, (await legacy.Send(new ConnectZaloOaCommand("RT0", null))).Error.Code);

        var id = await legacy.WithScope(sp => sp.GetRequiredService<IChannelMessageSender>()
            .QueueAsync(new ChannelMessageRequest("Zalo", "123456789012", "Tin", null, "Test", null)));
        Assert.True(id.IsSuccess);
        await legacy.WithScope(sp => sp.GetRequiredService<ChannelDispatcher>().RunAsync(10, default));
        Assert.Equal("STATIC", Assert.Single(_zalo.Sends).AccessToken);
    }

    [Fact]
    public void Tokens_encrypted_with_another_secret_key_cannot_be_read()
    {
        var a = new ZaloTokenProtector(Options.Create(new ChannelOptions { Zalo = { SecretKey = "key-a" } }));
        var b = new ZaloTokenProtector(Options.Create(new ChannelOptions { Zalo = { SecretKey = "key-b" } }));
        var stored = a.Protect("token-value");
        Assert.NotEqual(stored, a.Protect("token-value")); // nonce ngẫu nhiên
        Assert.Equal("token-value", a.Unprotect(stored));
        Assert.Null(b.Unprotect(stored));
        Assert.Null(a.Unprotect("v1:not-base64!"));
    }

    private async Task Queue(string userId, string body) => Assert.True((await _app.WithScope(sp =>
        sp.GetRequiredService<IChannelMessageSender>().QueueAsync(new ChannelMessageRequest("Zalo", userId, body, null, "Test", null)))).IsSuccess);

    private Task<int> Dispatch() => _app.WithScope(sp => sp.GetRequiredService<ChannelDispatcher>().RunAsync(50, default));

    private Task<bool> KeepAlive() => _app.WithScope(sp => sp.GetRequiredService<ZaloTokenProvider>().KeepAliveAsync(default));

    private Task<List<ChannelMessage>> Messages() => _app.WithScope(sp => sp.GetRequiredService<CommunicationDbContext>().ChannelMessages.AsNoTracking().ToListAsync());

    private Task<ZaloOAConnection> Connection() => _app.WithScope(sp => sp.GetRequiredService<CommunicationDbContext>().ZaloOAConnections.AsNoTracking().SingleAsync());

    public void Dispose() => _app.Dispose();

    /// <summary>
    /// Giả lập máy chủ Zalo: OAuth v4 (mỗi lần làm mới trả cặp token đánh số tăng dần), OpenAPI v3 tin Tư vấn, ZBS (danh sách/chi tiết mẫu, gửi mẫu qua SĐT).
    /// </summary>
    internal sealed class FakeZalo : HttpMessageHandler, IHttpClientFactory
    {
        public List<(string RefreshToken, string AppId, string GrantType, string? SecretKey)> Refreshes { get; } = [];
        public List<(string? AccessToken, string Body)> Sends { get; } = [];
        public List<(string? AccessToken, string Body)> TemplateSends { get; } = [];
        public Queue<string> SendReplies { get; } = new();
        public Queue<string> TemplateReplies { get; } = new();
        public bool RejectRefresh { get; set; }

        /// <summary>Mẫu ZBS trên Zalo: id → JSON "data" của template/info/v2.</summary>
        public Dictionary<string, string> Templates { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            var token = request.Headers.TryGetValues("access_token", out var t) ? t.Single() : null;
            var uri = request.RequestUri!;
            if (uri.Host == "oauth.zaloapp.com")
            {
                var form = body.Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
                Refreshes.Add((form["refresh_token"], form["app_id"], form["grant_type"],
                    request.Headers.TryGetValues("secret_key", out var s) ? s.Single() : null));
                if (RejectRefresh) return Json("""{"error_name":"Invalid parameter","error_reason":"Invalid refresh token","error":-14014}""");
                var n = Refreshes.Count;
                return Json($$"""{"access_token":"AT{{n}}","refresh_token":"RT{{n}}","expires_in":"90000"}""");
            }
            if (uri.Host == "business.openapi.zalo.me")
            {
                if (uri.AbsolutePath == "/template/all")
                {
                    var offset = int.Parse(System.Web.HttpUtility.ParseQueryString(uri.Query)["offset"]!);
                    var page = Templates.Keys.Skip(offset).Take(100).Select(id => $$"""{"templateId":"{{id}}","templateName":"T{{id}}","status":"ENABLE"}""");
                    return Json("{\"error\":0,\"message\":\"Success\",\"data\":[" + string.Join(",", page) + "],\"metadata\":{\"total\":" + Templates.Count + "}}");
                }
                if (uri.AbsolutePath == "/template/info/v2")
                {
                    var id = System.Web.HttpUtility.ParseQueryString(uri.Query)["template_id"]!;
                    return Json("""{"error":0,"message":"Success","data":""" + Templates[id] + "}");
                }
                Assert.Equal("/message/template", uri.AbsolutePath);
                TemplateSends.Add((token, body));
                return Json(TemplateReplies.TryDequeue(out var r) ? r
                    : "{\"error\":0,\"message\":\"Success\",\"data\":{\"msg_id\":\"zbs-" + TemplateSends.Count
                      + "\",\"sent_time\":\"1\",\"quota\":{\"dailyQuota\":\"500\",\"remainingQuota\":\"499\"}}}");
            }
            Assert.Equal("https://openapi.zalo.me/v3.0/oa/message/cs", uri.ToString());
            Sends.Add((token, body));
            return Json(SendReplies.TryDequeue(out var reply) ? reply
                : $$"""{"data":{"message_id":"msg-{{Sends.Count}}","user_id":"x"},"error":0,"message":"Success"}""");
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
