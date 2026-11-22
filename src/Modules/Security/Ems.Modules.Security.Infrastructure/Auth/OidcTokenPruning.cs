using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Ems.Modules.Security.Infrastructure.Auth;

/// <summary>
/// Dọn bảng kỹ thuật OIDC (Security.OIDC_Token, OIDC_Authorization) – chốt 2026-11-22 (ADR-0006): xóa dòng tạo trước <see cref="RetentionDays"/> ngày
/// và đã hết hạn/không còn hiệu lực. Không phải dữ liệu nghiệp vụ (lịch sử đăng nhập nằm ở nhật ký kiểm toán Login_*), nên không thuộc quy tắc
/// "không xóa cứng" của hồ sơ nghiệp vụ.
/// </summary>
public sealed class OidcPruningOptions
{
    public const string SectionName = "Auth:Oidc:Pruning";

    public bool Enabled { get; set; } = true;

    /// <summary>Chỉ xóa dòng tạo trước số ngày này (mặc định 30). Luôn được nâng lên tối thiểu hạn refresh token + 1 ngày.</summary>
    public int RetentionDays { get; set; } = 30;

    public int IntervalHours { get; set; } = 24;
}

public sealed class OidcTokenPruningJob(
    IServiceScopeFactory scopes,
    IOptions<OidcPruningOptions> pruning,
    IOptions<OidcOptions> oidc,
    TimeProvider clock,
    ILogger<OidcTokenPruningJob> logger) : IScheduledJob
{
    public string Name => "SEC.OidcTokenPrune";

    public TimeSpan Interval => TimeSpan.FromHours(Math.Max(1, pruning.Value.IntervalHours));

    /// <summary>Số ngày giữ thực tế: không bao giờ ngắn hơn hạn refresh token (refresh token còn dùng được, phát hiện dùng lại token đã xoay vòng).</summary>
    public int EffectiveRetentionDays => Math.Max(pruning.Value.RetentionDays, oidc.Value.RefreshTokenDays + 1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!pruning.Value.Enabled) return;
        if (pruning.Value.RetentionDays < EffectiveRetentionDays)
            logger.LogWarning("Auth:Oidc:Pruning:RetentionDays={Configured} ngắn hơn hạn refresh token – dùng {Effective} ngày.",
                pruning.Value.RetentionDays, EffectiveRetentionDays);

        var threshold = clock.GetUtcNow().AddDays(-EffectiveRetentionDays);
        using var scope = scopes.CreateScope();
        var tokens = await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().PruneAsync(threshold, cancellationToken);
        var authorizations = await scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>().PruneAsync(threshold, cancellationToken);
        logger.LogInformation("Dọn OIDC: {Tokens} token, {Authorizations} ủy quyền tạo trước {Threshold:u} và không còn hiệu lực.",
            tokens, authorizations, threshold);
    }
}

public static class OidcTokenPruningSetup
{
    /// <summary>
    /// Worker: chỉ cần lõi OpenIddict + bảng (không cần chứng chỉ ký/mã hóa của máy chủ OIDC). API đã đăng ký phần này trong AddEmsOidcServer.
    /// </summary>
    public static IServiceCollection AddEmsOidcTokenPruning(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OidcOptions>(configuration.GetSection(OidcOptions.SectionName));
        services.Configure<OidcPruningOptions>(configuration.GetSection(OidcPruningOptions.SectionName));
        services.AddEmsDbContext<AuthDbContext>(configuration, Persistence.SecurityDbContext.SchemaName, AuthDbContext.HistoryTable);
        services.AddOpenIddict().AddCore(o => o.UseEntityFrameworkCore().UseDbContext<AuthDbContext>());
        services.AddScoped<IScheduledJob, OidcTokenPruningJob>();
        return services;
    }
}
