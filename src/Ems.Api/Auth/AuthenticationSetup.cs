using System.Security.Claims;
using System.Text;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Security.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Ems.Api.Auth;

/// <summary>
/// Cấu hình JWT. TẠM THỜI cho tới khi chốt KT-01:
/// <list type="bullet">
/// <item>Có <c>Authority</c>: nhận token từ nhà cung cấp OIDC (OpenIddict/AD FS…), token phải mang claim <c>company_id</c>.</item>
/// <item>Không có <c>Authority</c>: ký HMAC bằng <c>SigningKey</c> (user-secrets/biến môi trường), dùng với endpoint Dev-Token.</item>
/// </list>
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Auth:Jwt";

    public string? Authority { get; set; }
    public string Issuer { get; set; } = "ems-api";
    public string Audience { get; set; } = "ems-api";
    public string? SigningKey { get; set; }
    public int AccessTokenMinutes { get; set; } = 60;

    public SymmetricSecurityKey CreateSigningKey()
    {
        if (string.IsNullOrWhiteSpace(SigningKey) || Encoding.UTF8.GetByteCount(SigningKey) < 32)
            throw new InvalidOperationException(
                "Thiếu Auth:Jwt:SigningKey (tối thiểu 32 ký tự). Dev: dotnet user-secrets set \"Auth:Jwt:SigningKey\" \"<chuỗi ngẫu nhiên>\" " +
                "--project src/Ems.Api; triển khai: biến môi trường Auth__Jwt__SigningKey.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
    }
}

public static class AuthenticationSetup
{
    public static IServiceCollection AddEmsAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(JwtOptions.SectionName);
        services.Configure<JwtOptions>(section);
        var jwt = section.Get<JwtOptions>() ?? new JwtOptions();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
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
            };

            if (!string.IsNullOrWhiteSpace(jwt.Authority))
            {
                options.Authority = jwt.Authority;
            }
            else
            {
                options.TokenValidationParameters.ValidateIssuerSigningKey = true;
                options.TokenValidationParameters.IssuerSigningKey = jwt.CreateSigningKey();
            }

            options.Events = new JwtBearerEvents { OnTokenValidated = ValidateSessionAsync };
        });

        // Mọi endpoint mặc định yêu cầu đăng nhập; quyền chi tiết kiểm tra ở pipeline use case.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    /// <summary>AC12 "Phiên còn hợp lệ" · FR-IAM-007 · NFR-SEC-002: tài khoản bị khóa hoặc phiên bị thu hồi → 401.</summary>
    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (principal is null
            || !Guid.TryParse(principal.FindFirstValue(EmsClaimTypes.Subject), out var userId)
            || !Guid.TryParse(principal.FindFirstValue(EmsClaimTypes.CompanyId), out var companyId))
        {
            context.Fail("Token thiếu sub hoặc company_id.");
            return;
        }

        var issuedAt = long.TryParse(principal.FindFirstValue(EmsClaimTypes.IssuedAt), out var iat)
            ? DateTimeOffset.FromUnixTimeSeconds(iat)
            : new DateTimeOffset(context.SecurityToken.ValidFrom, TimeSpan.Zero);

        var security = context.HttpContext.RequestServices.GetRequiredService<ISecurityModuleApi>();
        var result = await security.ValidateSessionAsync(userId, companyId, issuedAt, context.HttpContext.RequestAborted);
        if (result != SessionValidationResult.Valid) context.Fail($"Phiên không hợp lệ: {result}.");
    }
}
