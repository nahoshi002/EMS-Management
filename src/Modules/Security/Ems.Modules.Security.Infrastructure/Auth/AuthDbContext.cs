using Ems.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;

namespace Ems.Modules.Security.Infrastructure.Auth;

/// <summary>
/// KT-01 (ADR-0006): bảng kỹ thuật của máy chủ OIDC (OpenIddict) – client, mã ủy quyền, refresh token. Không thuộc sổ dữ liệu 06 nên
/// không kế thừa <see cref="EmsDbContext"/> (không Company_ID/Audit_Log); OpenIddict tự dọn token hết hạn. Nằm trong schema Security,
/// bảng lịch sử migration riêng.
/// </summary>
public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options)
{
    public const string HistoryTable = "__EFMigrationsHistory_Auth";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Persistence.SecurityDbContext.SchemaName);
        modelBuilder.UseOpenIddict();
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<OpenIddictEntityFrameworkCoreApplication>().ToTable("OIDC_Application");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreAuthorization>().ToTable("OIDC_Authorization");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreScope>().ToTable("OIDC_Scope");
        modelBuilder.Entity<OpenIddictEntityFrameworkCoreToken>().ToTable("OIDC_Token");
    }
}

public sealed class AuthDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<AuthDbContext>
{
    protected override string Schema => Persistence.SecurityDbContext.SchemaName;

    protected override string HistoryTable => AuthDbContext.HistoryTable;

    protected override AuthDbContext Create(DbContextOptions<AuthDbContext> options, EmsDbContextServices services) => new(options);
}
