using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Infrastructure.Sending;

/// <summary>
/// Mã hóa token Zalo lưu CSDL: AES-256-GCM, khóa dẫn xuất HKDF-SHA256 từ Channels:Zalo:SecretKey (không lưu khóa riêng). Đổi SecretKey → token cũ không
/// giải mã được → trạng thái "cần kết nối lại". Định dạng "v1:" + base64(nonce 12 | tag 16 | bản mã).
/// </summary>
internal sealed class ZaloTokenProtector(IOptions<ChannelOptions> options) : IZaloTokenProtector
{
    private const string Prefix = "v1:";
    private static readonly byte[] Info = Encoding.UTF8.GetBytes("EMS.Zalo.OA.Token.v1");

    public string Protect(string token)
    {
        var key = Key() ?? throw new InvalidOperationException("Thiếu Channels:Zalo:SecretKey – không mã hóa được token Zalo.");
        var plain = Encoding.UTF8.GetBytes(token);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plain.Length];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        return Prefix + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public string? Unprotect(string protectedToken)
    {
        var key = Key();
        if (key is null || !protectedToken.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            var data = Convert.FromBase64String(protectedToken[Prefix.Length..]);
            if (data.Length < 28) return null;
            var plain = new byte[data.Length - 28];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }

    private byte[]? Key()
    {
        var secret = options.Value.Zalo.SecretKey;
        return string.IsNullOrWhiteSpace(secret) ? null : HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret), 32, info: Info);
    }
}

/// <summary>
/// Làm mới token Zalo OA (OAuth v4): POST form refresh_token/app_id/grant_type=refresh_token, header secret_key. Thành công trả access_token,
/// refresh_token, expires_in (chuỗi số giây). Zalo trả JSON có error ≠ 0 (vd refresh token hết hạn/đã dùng) → bị từ chối; mạng/5xx → tạm thời.
/// </summary>
internal sealed class ZaloOAuthClient(IHttpClientFactory http) : IZaloOAuthClient
{
    public const string DefaultUrl = "https://oauth.zaloapp.com/v4/oa/access_token";

    public async Task<ZaloTokenPair> RefreshAsync(string appId, string secretKey, string refreshToken, string? url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, string.IsNullOrWhiteSpace(url) ? DefaultUrl : url)
        {
            Content = new FormUrlEncodedContent([
                new("refresh_token", refreshToken), new("app_id", appId), new("grant_type", "refresh_token")]),
        };
        request.Headers.TryAddWithoutValidation("secret_key", secretKey);
        HttpResponseMessage response;
        try
        {
            response = await http.CreateClient("channels").SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new ZaloOAuthException($"Không gọi được máy chủ Zalo: {ex.Message}", rejected: false);
        }
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if ((int)response.StatusCode >= 500 || response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                throw new ZaloOAuthException($"Máy chủ Zalo lỗi HTTP {(int)response.StatusCode}.", rejected: false);
            JsonDocument json;
            try
            {
                json = JsonDocument.Parse(text);
            }
            catch (JsonException)
            {
                throw new ZaloOAuthException($"Phản hồi Zalo không hợp lệ (HTTP {(int)response.StatusCode}).", rejected: false);
            }
            using (json)
            {
                var root = json.RootElement;
                if (Str(root, "access_token") is { Length: > 0 } access && Str(root, "refresh_token") is { Length: > 0 } refresh)
                    return new ZaloTokenPair(access, refresh, int.TryParse(Str(root, "expires_in"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : 90_000);
                var code = Str(root, "error");
                var reason = Str(root, "error_description") ?? Str(root, "error_reason") ?? Str(root, "message") ?? Str(root, "error_name") ?? "không rõ lý do";
                throw new ZaloOAuthException($"Zalo từ chối làm mới token (error {code ?? "?"}): {reason}", rejected: true);
            }
        }
    }

    private static string? Str(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;
}

/// <summary>
/// Zalo OA – gửi tin Tư vấn dạng văn bản (OpenAPI v3: POST /v3.0/oa/message/cs, header access_token). Token lấy từ <see cref="ZaloTokenProvider"/>
/// (tự làm mới). Mã lỗi theo tài liệu Zalo: -216/-220 (token hỏng/hết hạn) → làm mới rồi gửi lại một lần; -32 (vượt hạn mức gọi), -200 (gửi thất bại),
/// HTTP 5xx, lỗi mạng → thử lại sau; mã khác → lỗi hẳn (không thử lại), ghi diễn giải tiếng Việt.
/// </summary>
internal sealed class ZaloOaProvider(IHttpClientFactory http, ZaloTokenProvider tokens) : IChannelProvider
{
    public const string DefaultUrl = "https://openapi.zalo.me/v3.0/oa/message/cs";

    public ChannelMessageChannel Channel => ChannelMessageChannel.Zalo;

    public string Mode => "Http";

    public async Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken)
    {
        var token = await tokens.GetAccessTokenAsync(forceRefresh: false, cancellationToken);
        if (token.IsFailure) return new ChannelSendResult(false, null, token.Error.Message);
        var (result, code) = await SendOnceAsync(message, options, token.Value, cancellationToken);
        if (code is not (-216 or -220)) return result;

        var renewed = await tokens.GetAccessTokenAsync(forceRefresh: true, cancellationToken);
        if (renewed.IsFailure) return new ChannelSendResult(false, null, $"{result.Error} – làm mới token thất bại: {renewed.Error.Message}");
        if (renewed.Value == token.Value) return result with { Permanent = false }; // token cố định (cách cũ) – không làm mới được
        return (await SendOnceAsync(message, options, renewed.Value, cancellationToken)).Result;
    }

    private async Task<(ChannelSendResult Result, int? Code)> SendOnceAsync(ChannelMessage message, ChannelProviderOptions options, string accessToken,
        CancellationToken cancellationToken)
    {
        var url = string.IsNullOrWhiteSpace(options.Url) ? DefaultUrl : options.Url;
        var payload = JsonSerializer.Serialize(new { recipient = new { user_id = message.Address }, message = new { text = message.Body } });
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("access_token", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await http.CreateClient("channels").SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            return (new ChannelSendResult(false, null, $"HTTP {(int)response.StatusCode}: {Cut(text)}",
                Permanent: (int)response.StatusCode is >= 400 and < 500 and not 408 and not 429), null);
        try
        {
            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            var error = root.TryGetProperty("error", out var e) && e.TryGetInt32(out var c) ? c : 0;
            if (error == 0)
            {
                var id = root.TryGetProperty("data", out var data) && data.TryGetProperty("message_id", out var mid) ? mid.GetString() : null;
                return (new ChannelSendResult(true, id, null), 0);
            }
            var zaloMessage = root.TryGetProperty("message", out var m) ? m.GetString() : null;
            // -213 chưa quan tâm OA, -230/-232 không tương tác trong 7 ngày: tin Tư vấn không tới được → có thể chuyển mẫu ZBS dự phòng (2026-11-23).
            return (new ChannelSendResult(false, null, ZaloErrorText.Describe(error, zaloMessage), Permanent: !ZaloErrorText.IsTransient(error),
                FallbackEligible: error is -213 or -230 or -232), error);
        }
        catch (JsonException)
        {
            return (new ChannelSendResult(false, null, $"Phản hồi Zalo không hợp lệ: {Cut(text)}"), null);
        }
    }

    private static string Cut(string text) => text.Length > 300 ? text[..300] : text;
}

/// <summary>Diễn giải mã lỗi Zalo OA OpenAPI (bảng mã lỗi trên developers.zalo.me, đối chiếu 2026-11-23).</summary>
public static class ZaloErrorText
{
    private static readonly Dictionary<int, string> Texts = new()
    {
        [-32] = "Vượt hạn mức gọi API của ứng dụng – sẽ thử lại sau",
        [-200] = "Zalo gửi tin thất bại – sẽ thử lại sau",
        [-201] = "Tham số không hợp lệ (kiểm tra Zalo user id, nội dung)",
        [-204] = "OA đã bị vô hiệu hóa",
        [-205] = "OA không tồn tại",
        [-209] = "Ứng dụng Zalo chưa được kích hoạt",
        [-210] = "Tham số vượt giới hạn cho phép (nội dung tối đa 2.000 ký tự)",
        [-211] = "OA đã hết hạn mức (quota) gửi tin",
        [-212] = "OA chưa đăng ký API này",
        [-213] = "Người nhận chưa quan tâm (follow) OA",
        [-214] = "Bài viết/nội dung đang được xử lý",
        [-216] = "Access token không hợp lệ",
        [-217] = "Người dùng đã chặn tin mời quan tâm",
        [-218] = "OA đã hết hạn mức nhận tin của người dùng này",
        [-219] = "Ứng dụng đã bị gỡ hoặc vô hiệu hóa",
        [-220] = "Access token đã hết hạn hoặc bị thu hồi",
        [-221] = "OA chưa được xác thực",
        [-223] = "Ứng dụng chưa được cấp quyền gửi tin và thông báo qua OA",
        [-224] = "OA cần mua gói dịch vụ để dùng tính năng này",
        [-227] = "Tài khoản người nhận bị khóa hoặc không hoạt động quá 45 ngày",
        [-230] = "Người nhận không tương tác với OA trong 7 ngày gần nhất – tin Tư vấn không gửi được (cần tin Giao dịch/ZBS Template)",
        [-232] = "Người nhận chưa tương tác với OA hoặc tương tác đã hết hạn",
        [-233] = "Loại tin không hợp lệ",
        [-234] = "Không gửi loại tin này vào ban đêm (22:00–06:00)",
        [-235] = "Tin không hợp lệ hoặc không được hỗ trợ",
        [-240] = "API phiên bản cũ (v2) đã ngừng – dùng v3",
        [-244] = "Người nhận đã hạn chế nhận tin từ OA",
        [-248] = "Nội dung vi phạm chính sách của Zalo",
        // ZBS Template Message (bảng mã lỗi ZBS, 2026-11-23).
        [-100] = "Lỗi không xác định phía Zalo – sẽ thử lại sau",
        [-108] = "Số điện thoại không hợp lệ",
        [-109] = "Template ID không hợp lệ",
        [-115] = "Tài khoản ZBS không đủ số dư",
        [-117] = "OA/ứng dụng chưa được cấp quyền dùng mẫu này",
        [-118] = "Số điện thoại không có tài khoản Zalo hoặc tài khoản bị vô hiệu",
        [-120] = "OA chưa mua gói dịch vụ cho tính năng này",
        [-1121] = "Dữ liệu tham số vượt giới hạn ký tự",
        [-1122] = "Thiếu tham số của mẫu",
        [-1124] = "Tham số sai định dạng",
        [-124] = "Access token không hợp lệ",
        [-131] = "Mẫu chưa được Zalo duyệt",
        [-133] = "Không gửi loại tin này từ 22:00 đến 07:00 – sẽ thử lại sau",
        [-135] = "OA chưa có quyền gửi tin qua số điện thoại (chưa xác thực hoặc gói miễn phí)",
        [-136] = "Ứng dụng chưa kết nối ZBS Account",
        [-137] = "Thanh toán ZBS Account thất bại (không đủ số dư)",
        [-138] = "Ứng dụng chưa được duyệt dùng API gửi tin qua số điện thoại",
        [-139] = "Người dùng từ chối nhận loại tin này",
        [-140] = "Người dùng không đủ điều kiện nhận loại tin này",
        [-141] = "Người dùng từ chối nhận tin qua số điện thoại từ OA",
        [-144] = "OA đã hết hạn mức gửi tin qua số điện thoại trong ngày – sẽ thử lại sau",
        [-145] = "OA không được gửi loại nội dung này",
        [-147] = "Mẫu đã hết hạn mức gửi trong ngày – sẽ thử lại sau",
        [-1471] = "Đã vượt giới hạn tin hậu mãi tới người này trong tháng",
        [-1472] = "Đã vượt giới hạn tin hậu mãi tới người này trong ngày",
    };

    /// <summary>
    /// Lỗi tạm thời (thử lại): -32 vượt hạn mức gọi, -200 gửi thất bại; ZBS: -100 lỗi không xác định, -133 khung giờ đêm, -144/-147 hết hạn mức ngày.
    /// </summary>
    public static bool IsTransient(int code) => code is -32 or -200 or -100 or -133 or -144 or -147;

    public static string Describe(int code, string? zaloMessage)
    {
        var text = Texts.TryGetValue(code, out var t) ? t : "Lỗi Zalo";
        var detail = string.IsNullOrWhiteSpace(zaloMessage) ? "" : $" ({zaloMessage})";
        return $"Zalo {code}: {text}{detail}";
    }
}

/// <summary>Worker: giữ vòng làm mới token Zalo OA cho mọi công ty đã kết nối (refresh token chỉ sống 3 tháng; access token 25 giờ).</summary>
internal sealed class ZaloTokenRefreshJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, ILogger<ZaloTokenRefreshJob> logger) : IScheduledJob
{
    public string Name => "EML.ZaloTokenRefresh";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
            if (await scope.ServiceProvider.GetRequiredService<ZaloTokenProvider>().KeepAliveAsync(cancellationToken))
                logger.LogInformation("Đã làm mới token Zalo OA cho công ty {CompanyId}.", companyId);
        }
    }
}
