using Ems.BuildingBlocks.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Cho <c>dotnet ef migrations add</c>. Tạo migration không cần kết nối CSDL;
/// đặt biến môi trường <c>EMS_DESIGN_CONNECTION</c> nếu muốn chạy lệnh cần kết nối.
/// </summary>
public abstract class DesignTimeDbContextFactoryBase<TContext> : IDesignTimeDbContextFactory<TContext> where TContext : DbContext
{
    protected abstract string Schema { get; }

    /// <summary>Phải trùng giá trị truyền cho AddEmsDbContext của context.</summary>
    protected virtual string HistoryTable => "__EFMigrationsHistory";

    public TContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("EMS_DESIGN_CONNECTION")
            ?? "Server=localhost;Database=EMS_Design;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<TContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable(HistoryTable, Schema))
            .Options;
        return Create(options, new EmsDbContextServices(new AnonymousCurrentUser(), TimeProvider.System, new DefaultCorrelationContext()));
    }

    protected abstract TContext Create(DbContextOptions<TContext> options, EmsDbContextServices services);
}

public sealed class SharedDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<SharedDbContext>
{
    protected override string Schema => SharedDbContext.SchemaName;

    protected override SharedDbContext Create(DbContextOptions<SharedDbContext> options, EmsDbContextServices services) =>
        new(options, services);
}
