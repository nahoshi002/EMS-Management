using System.Net;
using System.Net.Sockets;

namespace Ems.Modules.Platform.Application.Settings;

/// <summary>Phân giải tên máy → địa chỉ IP (tách riêng để kiểm thử không phụ thuộc DNS).</summary>
public interface IHostAddressResolver
{
    Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken);
}

public sealed class DnsHostAddressResolver : IHostAddressResolver
{
    public async Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        return await Dns.GetHostAddressesAsync(host, timeout.Token);
    }
}

/// <summary>
/// Chốt bảo mật 2026-12-06: địa chỉ dịch vụ ngoài mà MÁY CHỦ EMS gọi tới kèm khóa bí mật (SmartCA, API ngân hàng, SMS) phải là https và không trỏ vào
/// mạng nội bộ / máy này / dải siêu dữ liệu đám mây – chặn việc đổi cấu hình để máy chủ gửi mật khẩu, lệnh chi tới máy lạ hoặc dò mạng nội bộ (SSRF).
/// Máy chủ SMTP được dùng IP nội bộ (thư của bệnh viện thường đi qua máy chủ thư trong LAN) nên không thuộc nhóm này.
/// </summary>
public static class OutboundUrlGuard
{
    /// <summary>Khóa cấu hình là địa chỉ máy chủ EMS gọi ra ngoài kèm thông tin xác thực.</summary>
    public static bool IsOutbound(string key) =>
        key.Equals("Signing:SmartCa:BaseUrl", StringComparison.OrdinalIgnoreCase)
        || key.Equals("Channels:Sms:Url", StringComparison.OrdinalIgnoreCase)
        || key.StartsWith("Banking:", StringComparison.OrdinalIgnoreCase) && key.EndsWith(":BaseUrl", StringComparison.OrdinalIgnoreCase);

    /// <summary>Trả lời lỗi (đã dịch) hoặc null nếu địa chỉ được phép.</summary>
    public static async Task<string?> CheckAsync(string value, IHostAddressResolver resolver, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return Texts.T("Địa chỉ dịch vụ ngoài phải dùng https.");
        if (!string.IsNullOrEmpty(uri.UserInfo)) return Texts.T("Không ghi tên đăng nhập/mật khẩu trong địa chỉ.");
        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.IdnHost, out var literal)) addresses = [literal];
        else
        {
            try
            {
                addresses = await resolver.ResolveAsync(uri.IdnHost, cancellationToken);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
            {
                return Texts.T("Không phân giải được tên máy chủ của địa chỉ này.");
            }
        }
        if (addresses.Length == 0) return Texts.T("Không phân giải được tên máy chủ của địa chỉ này.");
        return addresses.Any(IsBlocked) ? Texts.T("Địa chỉ trỏ vào mạng nội bộ hoặc chính máy chủ – không được dùng cho dịch vụ ngoài.") : null;
    }

    /// <summary>IP nội bộ, máy này, link-local (gồm 169.254.169.254 siêu dữ liệu đám mây), CGNAT, multicast, chưa xác định, IPv6 ULA/site-local.</summary>
    public static bool IsBlocked(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.None)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 10
                || b[0] == 127
                || b[0] == 0
                || b[0] == 172 && b[1] is >= 16 and <= 31
                || b[0] == 192 && b[1] == 168
                || b[0] == 169 && b[1] == 254
                || b[0] == 100 && b[1] is >= 64 and <= 127
                || b[0] >= 224;
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || (b[0] & 0xFE) == 0xFC;
        }
        return true;
    }
}
