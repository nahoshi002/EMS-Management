using System.Security.Cryptography.X509Certificates;
using Ems.BuildingBlocks.Infrastructure;
using Ems.Modules.Security.Application.Credentials;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Ems.Modules.Security.Infrastructure.Auth;

/// <summary>Client OIDC khai báo trong cấu hình (web + cổng khách hàng dùng chung <c>ems-web</c>; app <c>ems-mobile</c>).</summary>
public sealed class OidcClientOptions
{
    public string ClientId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string[] RedirectUris { get; set; } = [];
    public string[] PostLogoutRedirectUris { get; set; } = [];
}

/// <summary>Cấu hình máy chủ OIDC (KT-01). Biến môi trường: <c>Auth__Oidc__Issuer</c>, <c>Auth__Oidc__SigningCertificatePath</c>…</summary>
public sealed class OidcOptions
{
    public const string SectionName = "Auth:Oidc";

    /// <summary>Địa chỉ công khai (vd https://ems.nah.local/). Trống = suy ra từ request (chỉ nên dùng ở Development).</summary>
    public string? Issuer { get; set; }

    public int AccessTokenMinutes { get; set; } = 60;
    public int RefreshTokenDays { get; set; } = 14;

    /// <summary>Thời gian giữ phiên đăng nhập trên trang /account (cookie) để không phải nhập lại khi web làm mới.</summary>
    public int LoginSessionHours { get; set; } = 8;

    /// <summary>Tệp PFX khóa ký/mã hóa token (ngoài Development bắt buộc; đặt trong EMS_SECRETS_DIR).</summary>
    public string? SigningCertificatePath { get; set; }
    public string? EncryptionCertificatePath { get; set; }
    public string? CertificatePassword { get; set; }

    public OidcClientOptions[] Clients { get; set; } = [];
}

public static class OidcServerSetup
{
    /// <summary>Cookie của trang đăng nhập /account – chỉ dùng giữa trang đăng nhập và /connect/authorize, KHÔNG dùng cho API.</summary>
    public const string LoginScheme = "EmsLogin";

    /// <summary>Claim trên cookie đăng nhập: người dùng còn phải đổi mật khẩu trước khi được cấp mã.</summary>
    public const string MustChangeClaim = "ems_must_change";

    public static IServiceCollection AddEmsOidcServer(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        var section = configuration.GetSection(OidcOptions.SectionName);
        services.Configure<OidcOptions>(section);
        var options = section.Get<OidcOptions>() ?? new OidcOptions();

        // Sau nginx (TLS kết thúc ở nginx) API chỉ thấy http://ems-api:8080 – issuer phải khai báo, không suy từ yêu cầu.
        if (!isDevelopment && string.IsNullOrWhiteSpace(options.Issuer))
            throw new InvalidOperationException(
                "Thiếu Auth__Oidc__Issuer: địa chỉ HTTPS công khai của EMS (vd https://ems.nah.local/). Xem deploy/README.md mục Đăng nhập.");
        // Trình duyệt luôn dùng HTTPS tới nginx → cookie đăng nhập/chống giả mạo luôn Secure ngoài Development.
        var secure = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;

        services.AddEmsDbContext<AuthDbContext>(configuration, Persistence.SecurityDbContext.SchemaName, AuthDbContext.HistoryTable);
        services.AddScoped<OidcClientSynchronizer>();
        services.AddAntiforgery(o =>
        {
            o.Cookie.Name = ".ems.af";
            o.FormFieldName = "__af";
            o.Cookie.SecurePolicy = secure;
        });

        services.AddAuthentication().AddCookie(LoginScheme, o =>
        {
            o.Cookie.Name = ".ems.login";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = secure;
            o.Cookie.Path = "/";
            o.LoginPath = AccountEndpoints.LoginPath;
            o.ReturnUrlParameter = "returnUrl";
            o.ExpireTimeSpan = TimeSpan.FromHours(options.LoginSessionHours);
            o.SlidingExpiration = false;
        });

        services.AddOpenIddict()
            .AddCore(o => o.UseEntityFrameworkCore().UseDbContext<AuthDbContext>())
            .AddServer(o =>
            {
                o.SetAuthorizationEndpointUris("connect/authorize")
                    .SetTokenEndpointUris("connect/token")
                    .SetEndSessionEndpointUris("connect/endsession");

                // Mã ủy quyền + PKCE bắt buộc (client công khai: SPA, app), refresh token xoay vòng.
                o.AllowAuthorizationCodeFlow().AllowRefreshTokenFlow().RequireProofKeyForCodeExchange();
                o.RegisterScopes(Scopes.OpenId, Scopes.Profile, Scopes.OfflineAccess);
                o.SetAccessTokenLifetime(TimeSpan.FromMinutes(options.AccessTokenMinutes));
                o.SetRefreshTokenLifetime(TimeSpan.FromDays(options.RefreshTokenDays));
                if (!string.IsNullOrWhiteSpace(options.Issuer)) o.SetIssuer(new Uri(options.Issuer, UriKind.Absolute));

                if (!string.IsNullOrWhiteSpace(options.SigningCertificatePath) && !string.IsNullOrWhiteSpace(options.EncryptionCertificatePath))
                {
                    o.AddSigningCertificate(LoadCertificate(options.SigningCertificatePath, options.CertificatePassword));
                    o.AddEncryptionCertificate(LoadCertificate(options.EncryptionCertificatePath, options.CertificatePassword));
                }
                else if (isDevelopment)
                {
                    o.AddDevelopmentSigningCertificate().AddDevelopmentEncryptionCertificate();
                }
                else
                {
                    throw new InvalidOperationException(
                        "Thiếu chứng chỉ ký/mã hóa token OIDC: đặt Auth__Oidc__SigningCertificatePath, Auth__Oidc__EncryptionCertificatePath " +
                        "(tệp .pfx trong EMS_SECRETS_DIR) và Auth__Oidc__CertificatePassword. Xem deploy/README.md mục Đăng nhập.");
                }

                o.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough()
                    .EnableEndSessionEndpointPassthrough()
                    .DisableTransportSecurityRequirement(); // TLS kết thúc ở nginx; API chỉ nghe trong mạng nội bộ của Docker
            })
            .AddValidation(o =>
            {
                o.UseLocalServer();
                o.UseAspNetCore();
            });

        return services;
    }

    private static X509Certificate2 LoadCertificate(string path, string? password) =>
        X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.EphemeralKeySet);
}

/// <summary>Đồng bộ client OIDC từ cấu hình vào bảng OIDC_Application lúc khởi động (thêm mới hoặc cập nhật redirect).</summary>
public sealed class OidcClientSynchronizer(
    IOpenIddictApplicationManager applications,
    Microsoft.Extensions.Options.IOptions<OidcOptions> options,
    ILogger<OidcClientSynchronizer> logger)
{
    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        foreach (var client in options.Value.Clients.Where(c => !string.IsNullOrWhiteSpace(c.ClientId)))
        {
            var descriptor = new OpenIddictApplicationDescriptor
            {
                ClientId = client.ClientId,
                DisplayName = string.IsNullOrWhiteSpace(client.DisplayName) ? client.ClientId : client.DisplayName,
                ClientType = ClientTypes.Public,
                ApplicationType = ApplicationTypes.Web,
                ConsentType = ConsentTypes.Implicit,
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.Endpoints.EndSession,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.GrantTypes.RefreshToken,
                    Permissions.ResponseTypes.Code,
                    Permissions.Scopes.Profile,
                    Permissions.Prefixes.Scope + Scopes.OfflineAccess,
                },
                Requirements = { Requirements.Features.ProofKeyForCodeExchange },
            };
            foreach (var uri in client.RedirectUris) descriptor.RedirectUris.Add(new Uri(uri, UriKind.Absolute));
            foreach (var uri in client.PostLogoutRedirectUris) descriptor.PostLogoutRedirectUris.Add(new Uri(uri, UriKind.Absolute));

            var existing = await applications.FindByClientIdAsync(client.ClientId, cancellationToken);
            if (existing is null)
            {
                await applications.CreateAsync(descriptor, cancellationToken);
                logger.LogInformation("Đã tạo client OIDC {ClientId}.", client.ClientId);
            }
            else
            {
                await applications.UpdateAsync(existing, descriptor, cancellationToken);
            }
        }
    }
}

internal sealed class AspNetPasswordHasher : IPasswordHasher
{
    private static readonly Microsoft.AspNetCore.Identity.PasswordHasher<object> Hasher = new();
    private static readonly object User = new();

    public string Hash(string password) => Hasher.HashPassword(User, password);

    public bool Verify(string hash, string password) =>
        Hasher.VerifyHashedPassword(User, hash, password) != Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed;
}
