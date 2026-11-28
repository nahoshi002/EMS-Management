using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ems.Modules.Platform.Application.Signing;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Platform.Infrastructure.Signing;

// VNPT SmartCA – API SP769 (tài liệu tích hợp v4.0): POST JSON tới {BaseUrl}/v1/credentials/get_certificate, /v1/signatures/sign,
// /v1/signatures/sign/{transaction_id}/status. Xác thực bằng sp_id + sp_password trong thân; người ký = user_id (CCCD/CMND/hộ chiếu/MST).
// Chỉ ký hash: data_to_be_signed = hex SHA-256 của thuộc tính đã ký CMS ("second hash" trong mã mẫu VNPT); signature_value = chữ ký RSA base64.

public sealed record SmartCaCertificate(string SerialNumber, X509Certificate2 Certificate, IReadOnlyList<X509Certificate2> Chain);

/// <param name="State">Waiting, Signed, Rejected, Expired, Failed.</param>
public sealed record SmartCaStatus(string State, byte[]? Signature, string? Message);

public sealed class SmartCaException(string message) : Exception(message);

public interface ISmartCaClient
{
    /// <summary>Chứng thư đang dùng được (còn hạn, chưa thu hồi/tạm dừng) của người ký; ưu tiên dịch vụ SMARTCA.</summary>
    Task<SmartCaCertificate?> GetCertificateAsync(string userId, CancellationToken cancellationToken);

    /// <summary>Gửi yêu cầu ký hash; trả mã giao dịch phía CA để hỏi trạng thái.</summary>
    Task<string> SignHashAsync(string userId, string serialNumber, byte[] hash, string docId, string? description, CancellationToken cancellationToken);

    Task<SmartCaStatus> GetStatusAsync(string transactionId, CancellationToken cancellationToken);
}

internal sealed class HttpSmartCaClient(IHttpClientFactory http, IOptions<SmartCaOptions> options, TimeProvider clock) : ISmartCaClient
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public async Task<SmartCaCertificate?> GetCertificateAsync(string userId, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var response = await PostAsync<CertificateResponse>("v1/credentials/get_certificate",
            new { sp_id = o.SpId, sp_password = o.SpPassword, user_id = userId, serial_number = "", transaction_id = NewTransactionId() }, cancellationToken);
        var now = clock.GetUtcNow();
        var candidates = (response.Data?.UserCertificates ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.CertData) && IsActiveStatus(c.CertStatus))
            .Select(c => (Info: c, Cert: X509CertificateLoader.LoadCertificate(Convert.FromBase64String(c.CertData!))))
            .Where(x => x.Cert.NotBefore <= now && now < x.Cert.NotAfter)
            .OrderByDescending(x => string.Equals(x.Info.ServiceType, "SMARTCA", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(x => x.Cert.NotAfter)
            .ToList();
        if (candidates.Count == 0) return null;
        var (info, cert) = candidates[0];
        var chain = new[] { info.ChainData?.CaCert, info.ChainData?.RootCert }.Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(c!))).ToList();
        return new SmartCaCertificate(info.SerialNumber ?? cert.SerialNumber, cert, chain);
    }

    public async Task<string> SignHashAsync(string userId, string serialNumber, byte[] hash, string docId, string? description,
        CancellationToken cancellationToken)
    {
        var o = options.Value;
        var transactionId = NewTransactionId();
        var response = await PostAsync<SignResponse>("v1/signatures/sign", new
        {
            sp_id = o.SpId,
            sp_password = o.SpPassword,
            user_id = userId,
            transaction_id = transactionId,
            transaction_desc = description,
            serial_number = serialNumber,
            time_stamp = clock.GetUtcNow().ToString("yyyyMMddHHmmss") + "Z",
            sign_files = new[] { new { file_type = "pdf", data_to_be_signed = Convert.ToHexStringLower(hash), doc_id = docId, sign_type = "hash" } },
        }, cancellationToken);
        if (response.StatusCode != 200) throw new SmartCaException(Describe(response.StatusCode, response.Message));
        return response.Data?.TransactionId ?? transactionId;
    }

    public async Task<SmartCaStatus> GetStatusAsync(string transactionId, CancellationToken cancellationToken)
    {
        var response = await PostAsync<StatusResponse>($"v1/signatures/sign/{Uri.EscapeDataString(transactionId)}/status", new { }, cancellationToken);
        var message = response.Message ?? "";
        var signature = response.Data?.Signatures?.FirstOrDefault()?.SignatureValue;
        if (response.StatusCode == 200 && message.Equals("SUCCESS", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(signature))
            return new SmartCaStatus("Signed", Convert.FromBase64String(signature), message);
        var lower = message.ToLowerInvariant();
        if (lower.Contains("reject") || lower.Contains("cancel") || lower.Contains("deny")) return new SmartCaStatus("Rejected", null, message);
        if (lower.Contains("expire") || lower.Contains("timeout")) return new SmartCaStatus("Expired", null, message);
        if (response.StatusCode is 401 or 403) return new SmartCaStatus("Failed", null, Describe(response.StatusCode, message));
        return new SmartCaStatus("Waiting", null, message);
    }

    private async Task<T> PostAsync<T>(string path, object body, CancellationToken cancellationToken) where T : class
    {
        var baseUrl = options.Value.BaseUrl.TrimEnd('/');
        using var response = await http.CreateClient("smartca").PostAsJsonAsync($"{baseUrl}/{path}", body, Json, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            return JsonSerializer.Deserialize<T>(text) ?? throw new SmartCaException($"VNPT SmartCA trả HTTP {(int)response.StatusCode} không có nội dung.");
        }
        catch (JsonException)
        {
            throw new SmartCaException($"VNPT SmartCA trả HTTP {(int)response.StatusCode}: {(text.Length > 200 ? text[..200] : text)}");
        }
    }

    /// <summary>Mã lỗi thường gặp (tài liệu SP769 mục 3.1).</summary>
    private static string Describe(int code, string? message) => code switch
    {
        401 => $"Tài khoản SP hoặc người dùng SmartCA không hợp lệ ({message}).",
        403 => $"Chứng thư số không hợp lệ ({message}).",
        400 => $"Yêu cầu không hợp lệ ({message}).",
        _ => $"VNPT SmartCA báo lỗi {code}: {message}",
    };

    private static bool IsActiveStatus(string? status) =>
        string.IsNullOrWhiteSpace(status) || status.Contains("hoạt động", StringComparison.OrdinalIgnoreCase)
        || status.Contains("active", StringComparison.OrdinalIgnoreCase) || status.Contains("valid", StringComparison.OrdinalIgnoreCase);

    private static string NewTransactionId() => "EMS_" + Guid.NewGuid().ToString("N");

    private sealed record CertificateResponse(
        [property: JsonPropertyName("status_code")] int StatusCode,
        [property: JsonPropertyName("message")] string? Message,
        [property: JsonPropertyName("data")] CertificateData? Data);

    private sealed record CertificateData([property: JsonPropertyName("user_certificates")] List<UserCertificate>? UserCertificates);

    private sealed record UserCertificate(
        [property: JsonPropertyName("service_type")] string? ServiceType,
        [property: JsonPropertyName("cert_status")] string? CertStatus,
        [property: JsonPropertyName("serial_number")] string? SerialNumber,
        [property: JsonPropertyName("cert_data")] string? CertData,
        [property: JsonPropertyName("chain_data")] ChainData? ChainData);

    private sealed record ChainData(
        [property: JsonPropertyName("ca_cert")] string? CaCert,
        [property: JsonPropertyName("root_cert")] string? RootCert);

    private sealed record SignResponse(
        [property: JsonPropertyName("status_code")] int StatusCode,
        [property: JsonPropertyName("message")] string? Message,
        [property: JsonPropertyName("data")] SignData? Data);

    private sealed record SignData([property: JsonPropertyName("transaction_id")] string? TransactionId);

    private sealed record StatusResponse(
        [property: JsonPropertyName("status_code")] int StatusCode,
        [property: JsonPropertyName("message")] string? Message,
        [property: JsonPropertyName("data")] StatusData? Data);

    private sealed record StatusData([property: JsonPropertyName("signatures")] List<SignatureItem>? Signatures);

    private sealed record SignatureItem([property: JsonPropertyName("signature_value")] string? SignatureValue);
}

/// <summary>
/// Chế độ "Fake" (máy dev, UAT nội bộ, kiểm thử): mỗi số định danh có một chứng thư tự ký tạo trong bộ nhớ; người ký "xác nhận" ở lần hỏi trạng thái đầu
/// tiên. Số định danh bắt đầu "000000" → giả lập người ký từ chối. KHÔNG có giá trị pháp lý.
/// </summary>
public sealed class FakeSmartCaClient(TimeProvider clock) : ISmartCaClient
{
    private static readonly ConcurrentDictionary<string, (X509Certificate2 Cert, RSA Key)> Keys = new();
    private readonly ConcurrentDictionary<string, (string UserId, byte[] Hash)> _pending = new();

    public Task<SmartCaCertificate?> GetCertificateAsync(string userId, CancellationToken cancellationToken)
    {
        var (cert, _) = Keys.GetOrAdd(userId, id => Create(id, clock.GetUtcNow()));
        return Task.FromResult<SmartCaCertificate?>(new SmartCaCertificate(cert.SerialNumber, cert, []));
    }

    public Task<string> SignHashAsync(string userId, string serialNumber, byte[] hash, string docId, string? description, CancellationToken cancellationToken)
    {
        var id = "FAKE_" + Guid.NewGuid().ToString("N");
        _pending[id] = (userId, hash);
        return Task.FromResult(id);
    }

    public Task<SmartCaStatus> GetStatusAsync(string transactionId, CancellationToken cancellationToken)
    {
        if (!_pending.TryRemove(transactionId, out var p)) return Task.FromResult(new SmartCaStatus("Failed", null, "Không có giao dịch giả lập."));
        if (p.UserId.StartsWith("000000", StringComparison.Ordinal)) return Task.FromResult(new SmartCaStatus("Rejected", null, "Người ký từ chối (giả lập)."));
        var key = Keys[p.UserId].Key;
        return Task.FromResult(new SmartCaStatus("Signed", key.SignHash(p.Hash, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), "SUCCESS"));
    }

    private static (X509Certificate2, RSA) Create(string userId, DateTimeOffset now)
    {
        var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN=Người ký thử {userId}, O=EMS giả lập SmartCA, C=VN", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        return (request.CreateSelfSigned(now.AddDays(-1), now.AddYears(1)), key);
    }
}
