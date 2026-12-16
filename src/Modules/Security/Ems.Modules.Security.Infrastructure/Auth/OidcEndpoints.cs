using System.Security.Claims;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Security.Application.Credentials;
using Ems.Modules.Security.Contracts;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Ems.Modules.Security.Infrastructure.Auth;

/// <summary>
/// Endpoint OIDC (passthrough của OpenIddict): authorize cấp mã cho người đã đăng nhập ở /account/login; token đổi mã/refresh token và
/// kiểm lại tài khoản (bị khóa/thu hồi phiên → từ chối, FR-IAM-007); endsession đăng xuất.
/// </summary>
public static class OidcEndpoints
{
    public static IEndpointRouteBuilder MapOidcEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/connect").AllowAnonymous().ExcludeFromDescription();
        group.MapMethods("/authorize", [HttpMethods.Get, HttpMethods.Post], AuthorizeAsync);
        group.MapPost("/token", TokenAsync);
        group.MapMethods("/endsession", [HttpMethods.Get, HttpMethods.Post], EndSessionAsync);
        return app;
    }

    private static async Task<IResult> AuthorizeAsync(HttpContext http, PasswordSignInService credentials, CancellationToken ct)
    {
        var request = http.GetOpenIddictServerRequest()
                      ?? throw new InvalidOperationException("Không đọc được yêu cầu OIDC.");
        var here = http.Request.PathBase + http.Request.Path + http.Request.QueryString;

        var principal = await AccountEndpoints.AuthenticateAsync(http);
        if (principal is null || request.HasPromptValue(PromptValues.Login))
            return Results.Redirect($"{AccountEndpoints.LoginPath}?returnUrl={Uri.EscapeDataString(here)}");

        var userId = Guid.Parse(principal.FindFirstValue(EmsClaimTypes.Subject)!);
        var companyId = Guid.Parse(principal.FindFirstValue(EmsClaimTypes.CompanyId)!);
        var state = await credentials.GetStateAsync(companyId, userId, ct);
        if (state is null || !state.Active)
        {
            await http.SignOutAsync(OidcServerSetup.LoginScheme);
            return Results.Redirect($"{AccountEndpoints.LoginPath}?returnUrl={Uri.EscapeDataString(here)}");
        }
        if (state.MustChange || AccountEndpoints.MustChange(principal))
            return Results.Redirect($"{AccountEndpoints.ChangePasswordPath}?returnUrl={Uri.EscapeDataString(here)}");

        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, userId.ToString())
            .SetClaim(EmsClaimTypes.CompanyId, companyId.ToString())
            .SetClaim(EmsClaimTypes.LoginName, state.LoginName)
            .SetClaim(Claims.Name, state.LoginName);
        identity.SetScopes(request.GetScopes());
        identity.SetDestinations(static claim => claim.Type switch
        {
            // Access token mang đủ claim API cần (sub, company_id, login); id token chỉ cần định danh để hiển thị.
            Claims.Name => [Destinations.AccessToken, Destinations.IdentityToken],
            _ => [Destinations.AccessToken],
        });

        return Results.SignIn(new ClaimsPrincipal(identity), null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<IResult> TokenAsync(HttpContext http, ISecurityModuleApi security, TimeProvider clock, CancellationToken ct)
    {
        var request = http.GetOpenIddictServerRequest()
                      ?? throw new InvalidOperationException("Không đọc được yêu cầu OIDC.");
        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
            return Reject(Errors.UnsupportedGrantType, Texts.T("Chỉ hỗ trợ authorization_code và refresh_token."));

        var principal = (await http.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal;
        if (principal is null
            || !Guid.TryParse(principal.GetClaim(Claims.Subject), out var userId)
            || !Guid.TryParse(principal.GetClaim(EmsClaimTypes.CompanyId), out var companyId))
            return Reject(Errors.InvalidGrant, Texts.T("Mã hoặc refresh token không hợp lệ."));

        // Tài khoản bị khóa hoặc phiên bị thu hồi SAU khi mã/refresh token được cấp → không cấp token mới.
        var issuedAt = principal.GetCreationDate() ?? clock.GetUtcNow();
        var session = await security.ValidateSessionAsync(userId, companyId, issuedAt, ct);
        if (session != SessionValidationResult.Valid)
            return Reject(Errors.InvalidGrant, Texts.T("Tài khoản đã bị khóa hoặc phiên đăng nhập đã bị thu hồi."));

        return Results.SignIn(principal, null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    // Chữ ký (HttpContext) → Task là RequestDelegate: trả IResult ở đây sẽ bị bỏ qua (đã gặp – đăng xuất trả 200 rỗng), nên gọi SignOutAsync trực tiếp.
    private static async Task EndSessionAsync(HttpContext http)
    {
        await http.SignOutAsync(OidcServerSetup.LoginScheme);
        // OpenIddict chuyển về post_logout_redirect_uri nếu hợp lệ với client; không có thì về "/".
        await http.SignOutAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, new AuthenticationProperties { RedirectUri = "/" });
    }

    private static IResult Reject(string error, string description) =>
        Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
        }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
}
