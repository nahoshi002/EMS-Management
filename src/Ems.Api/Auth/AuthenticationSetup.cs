using System.Security.Claims;
using System.Text;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Infrastructure.Auth;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Validation;
using OpenIddict.Validation.AspNetCore;

namespace Ems.Api.Auth;

/// <summary>
/// Token ký HMAC của endpoint Dev-Token – CHỈ Development (smoke, E2E, kiểm thử tải). Đăng nhập thật dùng máy chủ OIDC trong API (KT-01).
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Auth:Jwt";

    public string Issuer { get; set; } = "ems-api";
    public string Audience { get; set; } = "ems-api";
    public string? SigningKey { get; set; }
    public int AccessTokenMinutes { get; set; } = 60;

    public SymmetricSecurityKey CreateSigningKey()
    {
        if (string.IsNullOrWhiteSpace(SigningKey) || Encoding.UTF8.GetByteCount(SigningKey) < 32)
            throw new InvalidOperationException(
                "Thiếu Auth:Jwt:SigningKey (tối thiểu 32 ký tự). Dev: dotnet user-secrets set \"Auth:Jwt:SigningKey\" \"<chuỗi ngẫu nhiên>\" " +
                "--project src/Ems.Api.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
    }
}

public static class AuthenticationSetup
{
    /// <summary>Scheme mặc định: chọn cách kiểm theo token (OpenIddict cho token thật; HMAC Dev-Token chỉ ở Development).</summary>
    public const string BearerSelector = "EmsBearer";

    public static IServiceCollection AddEmsAuthentication(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        services.AddEmsOidcServer(configuration, isDevelopment);

        var authentication = services.AddAuthentication(BearerSelector);
        authentication.AddPolicyScheme(BearerSelector, "Bearer (OIDC hoặc Dev-Token)", o =>
            o.ForwardDefaultSelector = context => isDevelopment && IsDevToken(context.Request)
                ? JwtBearerDefaults.AuthenticationScheme
                : OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);

        if (isDevelopment)
        {
            var section = configuration.GetSection(JwtOptions.SectionName);
            services.Configure<JwtOptions>(section);
            var jwt = section.Get<JwtOptions>() ?? new JwtOptions();
            authentication.AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = EmsClaimTypes.LoginName,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.CreateSigningKey(),
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        if (!await IsSessionValidAsync(context.HttpContext, context.Principal!)) context.Fail("Phiên không hợp lệ.");
                    },
                };
            });
        }

        services.AddOpenIddict().AddValidation(o => o.AddEventHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>(handler => handler
            .UseInlineHandler(async context =>
            {
                if (context.AccessTokenPrincipal is not { } principal) return;
                var http = context.Transaction.GetHttpRequest()?.HttpContext;
                if (http is not null && !await IsSessionValidAsync(http, principal))
                    // Mô tả đi vào header WWW-Authenticate: chỉ được ASCII (Kestrel ném lỗi 500 với ký tự tiếng Việt).
                    context.Reject(OpenIddictConstants.Errors.InvalidToken, "The account is locked or the session has been revoked.");
            })
            .SetOrder(OpenIddictValidationHandlers.ValidateAccessToken.Descriptor.Order + 1_000)
            .SetType(OpenIddictValidationHandlerType.Custom)));

        // Mọi endpoint mặc định yêu cầu đăng nhập; quyền chi tiết kiểm tra ở pipeline use case.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    /// <summary>Dev-Token là JWS 3 phần; access token của OpenIddict được mã hóa (JWE 5 phần).</summary>
    private static bool IsDevToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        return header.AsSpan(7).Trim().Count('.') == 2;
    }

    /// <summary>
    /// AC12 "Phiên còn hợp lệ" · FR-IAM-007 · NFR-SEC-002: tài khoản bị khóa hoặc phiên bị thu hồi → token bị từ chối (401), kiểm ngay trong
    /// bước xác thực của từng scheme (OpenIddict, Dev-Token) để challenge trả invalid_token chứ không phải 403.
    /// </summary>
    private static async Task<bool> IsSessionValidAsync(HttpContext context, ClaimsPrincipal principal)
    {
        if (!Guid.TryParse(principal.FindFirstValue(EmsClaimTypes.Subject), out var userId)
            || !Guid.TryParse(principal.FindFirstValue(EmsClaimTypes.CompanyId), out var companyId))
            return false;

        var issuedAt = long.TryParse(principal.FindFirstValue(EmsClaimTypes.IssuedAt), out var iat)
            ? DateTimeOffset.FromUnixTimeSeconds(iat)
            : principal.GetCreationDate();
        if (issuedAt is null) return false;

        var security = context.RequestServices.GetRequiredService<ISecurityModuleApi>();
        return await security.ValidateSessionAsync(userId, companyId, issuedAt.Value, context.RequestAborted) == SessionValidationResult.Valid;
    }
}
