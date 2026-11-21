using Ems.BuildingBlocks.Infrastructure;
using Ems.Modules.Organization.Infrastructure;
using Ems.Modules.Security.Infrastructure;
using Ems.Modules.Security.Infrastructure.Auth;
using Microsoft.EntityFrameworkCore;

namespace Ems.Api.Startup;

public sealed class BootstrapOptions
{
    public const string SectionName = "Bootstrap";

    public bool Enabled { get; set; }
    public string CompanyCode { get; set; } = "NAH";
    public string CompanyName { get; set; } = "NAH Management";
    public string TimeZone { get; set; } = "Asia/Ho_Chi_Minh";
    public string AdminLoginName { get; set; } = "admin";
    public string AdminRoleCode { get; set; } = "ADMIN";
    public string AdminRoleName { get; set; } = "Quản trị kỹ thuật";

    /// <summary>
    /// BR-IAM-02: chỉ cấp cho ADMIN quyền quản trị tổ chức, tài khoản và cấu hình quy trình (ma trận sổ 06 SYS/ADMIN
    /// "Xem tạo sửa trình", không duyệt); quyền nghiệp vụ cấp riêng. Lấy từ cấu hình – không đặt mặc định vì binder nối thêm mảng.
    /// </summary>
    public string[] AdminPermissionPrefixes { get; set; } = [];

    /// <summary>
    /// KT-01: mật khẩu ban đầu của tài khoản quản trị (biến môi trường Bootstrap__AdminInitialPassword, KHÔNG để trong repo). Chỉ dùng khi
    /// tài khoản chưa có mật khẩu; người dùng buộc đổi ở lần đăng nhập đầu. Trống = không cấp (cấp sau qua "Cấp mật khẩu tạm").
    /// </summary>
    public string? AdminInitialPassword { get; set; }
}

/// <summary>Khởi tạo công ty, đồng bộ quyền, tài khoản hệ thống (roadmap GĐ 1). Chạy lại không tạo trùng.</summary>
public sealed class SystemBootstrapper(
    OrganizationBootstrapper organization,
    SecurityBootstrapper security,
    ILogger<SystemBootstrapper> logger)
{
    public async Task RunAsync(BootstrapOptions options, CancellationToken cancellationToken)
    {
        var companyId = await organization.EnsureCompanyAsync(options.CompanyCode, options.CompanyName, options.TimeZone, cancellationToken);
        await security.SyncPermissionsAsync(companyId, cancellationToken);
        var adminId = await security.EnsureAdministratorAsync(companyId, options.AdminLoginName, options.AdminRoleCode,
            options.AdminRoleName, options.AdminPermissionPrefixes, options.AdminInitialPassword, cancellationToken);
        logger.LogInformation("Khởi tạo xong công ty {CompanyCode} ({CompanyId}), tài khoản hệ thống {Login} ({UserId}).",
            options.CompanyCode, companyId, options.AdminLoginName, adminId);
    }
}

public static class StartupTasks
{
    /// <summary>
    /// Migration lúc khởi động chỉ bật cho CSDL Dev cục bộ (Database:ApplyMigrationsOnStartup).
    /// Môi trường dùng chung: chạy script --idempotent đã được duyệt (CLAUDE.md).
    /// </summary>
    public static async Task RunStartupTasksAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
        {
            foreach (var registration in services.GetServices<DbContextRegistration>())
            {
                var context = (DbContext)services.GetRequiredService(registration.ContextType);
                await context.Database.MigrateAsync();
            }
        }

        // KT-01: client OIDC (web, app) đồng bộ từ cấu hình ở MỌI môi trường – bảng đã có nhờ migration/script 03b.
        await services.GetRequiredService<OidcClientSynchronizer>().SyncAsync(CancellationToken.None);

        var bootstrap = app.Configuration.GetSection(BootstrapOptions.SectionName).Get<BootstrapOptions>() ?? new BootstrapOptions();
        if (bootstrap.Enabled) await services.GetRequiredService<SystemBootstrapper>().RunAsync(bootstrap, CancellationToken.None);
    }
}
