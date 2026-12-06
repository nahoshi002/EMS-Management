using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Ems.Api.Startup;

/// <summary>Giới hạn số yêu cầu mỗi phút theo địa chỉ IP cho các nhóm địa chỉ không cần đăng nhập (RateLimiting:*).</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    /// <summary>API chạy sau nginx: lấy IP người gọi từ phần tử cuối của X-Forwarded-For (nginx thêm vào). Chỉ bật khi đứng sau proxy tin cậy.</summary>
    public bool TrustForwardedFor { get; set; }

    /// <summary>Trang đăng nhập / đổi mật khẩu (GET + POST) – kèm khóa tài khoản sau 5 lần sai (KT-01).</summary>
    public int AccountPerMinute { get; set; } = 60;

    /// <summary>Trang khảo sát công khai gửi khách hàng.</summary>
    public int PublicSurveyPerMinute { get; set; } = 30;

    /// <summary>Máy chấm công tự đẩy (mỗi máy một IP, gửi vài giây một lần khi có lượt).</summary>
    public int TimeClockPerMinute { get; set; } = 600;

    /// <summary>Webhook Zalo OA (máy chủ Zalo gửi sự kiện).</summary>
    public int WebhookPerMinute { get; set; } = 600;
}

/// <summary>
/// Chốt bảo mật 2026-12-06: các địa chỉ không cần đăng nhập (đăng nhập, khảo sát công khai, máy chấm công, webhook Zalo) bị giới hạn số yêu cầu mỗi phút
/// theo IP – chống dò mật khẩu hàng loạt và làm nghẽn máy chủ. Địa chỉ cần đăng nhập không bị giới hạn ở đây (đã có quyền + phân trang). Vượt → 429.
/// Dùng bộ giới hạn có sẵn của ASP.NET Core (Microsoft.AspNetCore.RateLimiting trong shared framework – không thêm thư viện).
/// </summary>
public static class RateLimitingSetup
{
    public static IServiceCollection AddEmsRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>() ?? new RateLimitingOptions();
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "60";
                return ValueTask.CompletedTask;
            };
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
            {
                var group = options.Enabled ? GroupOf(http.Request.Path, options) : null;
                if (group is null) return RateLimitPartition.GetNoLimiter("none");
                var key = $"{group.Value.Name}|{ClientAddress(http, options.TrustForwardedFor)}";
                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = group.Value.PerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
            });
        });
        return services;
    }

    internal static (string Name, int PerMinute)? GroupOf(PathString path, RateLimitingOptions options)
    {
        if (path.StartsWithSegments("/account")) return ("account", options.AccountPerMinute);
        if (path.StartsWithSegments("/api/v1/Public/Survey")) return ("survey", options.PublicSurveyPerMinute);
        if (path.StartsWithSegments("/iclock")) return ("iclock", options.TimeClockPerMinute);
        if (path.StartsWithSegments("/api/v1/Public/Zalo/Webhook")) return ("webhook", options.WebhookPerMinute);
        return null;
    }

    internal static string ClientAddress(HttpContext http, bool trustForwardedFor)
    {
        if (trustForwardedFor && http.Request.Headers["X-Forwarded-For"].ToString() is { Length: > 0 } forwarded
            && IPAddress.TryParse(forwarded.Split(',').Last().Trim(), out var ip))
            return ip.ToString();
        return http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

}
