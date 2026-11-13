using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Security.Contracts;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Ems.Api.Auth;

public sealed record DevTokenRequest(string CompanyCode, string LoginName);

public sealed record DevTokenResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);

/// <summary>
/// CHỈ CHẠY Ở DEVELOPMENT. Cấp token cho tài khoản đang hoạt động mà không cần mật khẩu, để thử API khi KT-01
/// (tài khoản EMS hay AD/LDAP) chưa chốt. Sổ 06 không có cột mật khẩu cho [Security].[User].
/// </summary>
public static class DevTokenEndpoint
{
    public static void MapDevTokenEndpoint(this WebApplication app) =>
        app.MapPost("/api/v1/Auth/Dev-Token", async (
                DevTokenRequest request,
                IOrganizationModuleApi organization,
                ISecurityModuleApi security,
                IOptions<JwtOptions> options,
                TimeProvider clock,
                HttpContext http,
                CancellationToken ct) =>
            {
                if (string.IsNullOrWhiteSpace(request.CompanyCode) || string.IsNullOrWhiteSpace(request.LoginName))
                    return (Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Ok<DevTokenResponse>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult>)ProblemFactory.ToProblem(http,
                        Ems.SharedKernel.Results.Error.Validation("DEV_TOKEN_INVALID", "Cần mã công ty (companyCode) và tên đăng nhập (loginName)."));

                var companyId = await organization.FindActiveCompanyIdAsync(request.CompanyCode, ct);
                var userId = companyId is { } cid ? await security.FindActiveUserIdAsync(cid, request.LoginName, ct) : null;
                if (companyId is null || userId is null) return (Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Ok<DevTokenResponse>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult>)ProblemFactory.ToProblem(http, CommonErrors.Unauthenticated);

                var jwt = options.Value;
                var now = clock.GetUtcNow();
                var expires = now.AddMinutes(jwt.AccessTokenMinutes);
                var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
                {
                    Issuer = jwt.Issuer,
                    Audience = jwt.Audience,
                    IssuedAt = now.UtcDateTime,
                    NotBefore = now.UtcDateTime,
                    Expires = expires.UtcDateTime,
                    Claims = new Dictionary<string, object>
                    {
                        [EmsClaimTypes.Subject] = userId.Value.ToString(),
                        [EmsClaimTypes.CompanyId] = companyId.Value.ToString(),
                        [EmsClaimTypes.LoginName] = request.LoginName.Trim(),
                    },
                    SigningCredentials = new SigningCredentials(jwt.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
                });

                return TypedResults.Ok(new DevTokenResponse(token, "Bearer", expires));
            })
            .AllowAnonymous()
            .WithTags("Dev")
            .WithSummary("CHỈ DEV · Cấp token tạm cho tài khoản đang hoạt động (KT-01 chưa chốt)");
}
