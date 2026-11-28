using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Ems.Modules.Platform.Application.Signing;
using Ems.Modules.Platform.Infrastructure.Signing;
using Ems.UnitTests.Support;
using Microsoft.Extensions.Options;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Client VNPT SmartCA API SP769 đối chiếu tài liệu tích hợp v4.0 (mục 3.2–3.4) và mã mẫu Java SmartCA769: đường dẫn, tên trường, hash gửi dạng hex,
/// chữ ký nhận dạng base64, chọn chứng thư còn hiệu lực.
/// </summary>
public sealed class SmartCaClientTests
{
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 11, 28, 3, 0, 0, TimeSpan.Zero));

    private static (HttpSmartCaClient Client, Gateway Gateway) Create()
    {
        var gateway = new Gateway();
        var options = Options.Create(new SmartCaOptions { Mode = "Http", SpId = "4184.apps.signserviceapi.com", SpPassword = "sp-pass", BaseUrl = SmartCaOptions.UatUrl });
        return (new HttpSmartCaClient(gateway, options, Clock), gateway);
    }

    [Fact]
    public async Task Get_certificate_posts_sp_credentials_and_user_id_and_picks_a_valid_smartca_certificate()
    {
        var (client, gateway) = Create();
        using var key = RSA.Create(2048);
        var expired = SelfSigned(key, "CN=Hết hạn", Clock.Now.AddYears(-3), Clock.Now.AddDays(-1));
        var valid = SelfSigned(key, "CN=Nguyễn Văn A, O=Bệnh viện thử, C=VN", Clock.Now.AddYears(-1), Clock.Now.AddYears(1));
        var eseal = SelfSigned(key, "CN=Con dấu", Clock.Now.AddYears(-1), Clock.Now.AddYears(2));
        gateway.Respond("v1/credentials/get_certificate", $$$"""
            {"status_code":200,"message":"Success","data":{"user_certificates":[
              {"service_type":"SMARTCA","cert_status":"Đang hoạt động","serial_number":"5401OLD","cert_data":"{{{B64(expired)}}}","chain_data":{"ca_cert":null,"root_cert":null}},
              {"service_type":"ESEAL","cert_status":"Đang hoạt động","serial_number":"5401SEAL","cert_data":"{{{B64(eseal)}}}","chain_data":{"ca_cert":null,"root_cert":null}},
              {"service_type":"SMARTCA","cert_status":"Đang hoạt động","serial_number":"5401GOOD","cert_data":"{{{B64(valid)}}}","chain_data":{"ca_cert":"{{{B64(eseal)}}}","root_cert":null}}
            ]}}
            """);

        var certificate = await client.GetCertificateAsync("001099012345", CancellationToken.None);

        Assert.Equal("5401GOOD", certificate!.SerialNumber); // còn hạn, ưu tiên SMARTCA hơn ESEAL
        Assert.Single(certificate.Chain);
        var body = gateway.Bodies["v1/credentials/get_certificate"];
        Assert.Equal("4184.apps.signserviceapi.com", body.GetProperty("sp_id").GetString());
        Assert.Equal("sp-pass", body.GetProperty("sp_password").GetString());
        Assert.Equal("001099012345", body.GetProperty("user_id").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("transaction_id").GetString()));
        Assert.StartsWith("https://rmgateway.vnptit.vn/sca/sp769/", gateway.Urls[0]);
    }

    [Fact]
    public async Task Revoked_or_suspended_certificates_are_not_used()
    {
        var (client, gateway) = Create();
        using var key = RSA.Create(2048);
        var cert = SelfSigned(key, "CN=A", Clock.Now.AddYears(-1), Clock.Now.AddYears(1));
        gateway.Respond("v1/credentials/get_certificate", $$$"""
            {"status_code":200,"message":"Success","data":{"user_certificates":[{"service_type":"SMARTCA","cert_status":"Đã thu hồi","serial_number":"1","cert_data":"{{{B64(cert)}}}"}]}}
            """);

        Assert.Null(await client.GetCertificateAsync("001099012345", CancellationToken.None));
    }

    [Fact]
    public async Task Sign_sends_the_hash_as_hex_with_doc_id_and_status_returns_the_base64_signature()
    {
        var (client, gateway) = Create();
        var hash = SHA256.HashData("thuộc tính đã ký"u8);
        gateway.Respond("v1/signatures/sign", """{"status_code":200,"message":"sig_wait_for_user_confirm","data":{"transaction_id":"SP_CA_123456","tran_code":"acd9be84"}}""");

        var transactionId = await client.SignHashAsync("001099012345", "5401GOOD", hash, "EMS-ABC234", "VB-01 – Quyết định", CancellationToken.None);

        Assert.Equal("SP_CA_123456", transactionId);
        var body = gateway.Bodies["v1/signatures/sign"];
        Assert.Equal("5401GOOD", body.GetProperty("serial_number").GetString());
        Assert.Equal("VB-01 – Quyết định", body.GetProperty("transaction_desc").GetString());
        var file = body.GetProperty("sign_files")[0];
        Assert.Equal(Convert.ToHexStringLower(hash), file.GetProperty("data_to_be_signed").GetString());
        Assert.Equal(("EMS-ABC234", "pdf", "hash"), (file.GetProperty("doc_id").GetString(), file.GetProperty("file_type").GetString(), file.GetProperty("sign_type").GetString()));

        gateway.Respond("v1/signatures/sign/SP_CA_123456/status", """{"status_code":200,"message":"sig_wait_for_user_confirm","data":null}""");
        Assert.Equal("Waiting", (await client.GetStatusAsync("SP_CA_123456", CancellationToken.None)).State);

        gateway.Respond("v1/signatures/sign/SP_CA_123456/status",
            """{"status_code":200,"message":"SUCCESS","data":{"transaction_id":"SP_CA_123456","signatures":[{"doc_id":"EMS-ABC234","signature_value":"AQIDBA==","timestamp_signature":null}]}}""");
        var done = await client.GetStatusAsync("SP_CA_123456", CancellationToken.None);
        Assert.Equal("Signed", done.State);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, done.Signature);
    }

    [Theory]
    [InlineData(401, "SP_CREDENTIAL_INVALID")]
    [InlineData(403, "CREDENTIAL_STATUS_INVALID")]
    public async Task Sign_errors_from_the_gateway_are_reported(int code, string message)
    {
        var (client, gateway) = Create();
        gateway.Respond("v1/signatures/sign", $$"""{"status_code":{{code}},"message":"{{message}}","data":null}""");

        var error = await Assert.ThrowsAsync<SmartCaException>(() => client.SignHashAsync("1", "2", new byte[32], "EMS-X", null, CancellationToken.None));
        Assert.Contains(message, error.Message);
    }

    private static X509Certificate2 SelfSigned(RSA key, string subject, DateTimeOffset from, DateTimeOffset to) =>
        new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(from, to);

    private static string B64(X509Certificate2 cert) => Convert.ToBase64String(cert.RawData);

    private sealed class Gateway : HttpMessageHandler, IHttpClientFactory
    {
        private readonly Dictionary<string, string> _responses = [];

        public Dictionary<string, JsonElement> Bodies { get; } = [];

        public List<string> Urls { get; } = [];

        public void Respond(string path, string json) => _responses[path] = json;

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            var url = request.RequestUri!.ToString();
            Urls.Add(url);
            var path = url[(SmartCaOptions.UatUrl.Length + 1)..];
            Bodies[path] = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_responses[path], Encoding.UTF8, "application/json") };
        }
    }
}
