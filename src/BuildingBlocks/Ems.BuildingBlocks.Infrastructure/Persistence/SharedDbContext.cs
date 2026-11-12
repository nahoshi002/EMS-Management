using Microsoft.EntityFrameworkCore;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Sở hữu migration của bảng dùng chung <c>[Platform].[Audit_Log]</c> và <c>[Communication].[Outbox_Event]</c>.
/// Worker dùng context này để nhận việc Outbox; API dùng để ghi nhật ký từ chối truy cập.
/// Khi phân hệ SYS/EML được cài đầy đủ, chuyển quyền sở hữu sang context của phân hệ đó.
/// </summary>
public sealed class SharedDbContext(DbContextOptions<SharedDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services)
{
    public const string SchemaName = "Platform";

    public override string Schema => SchemaName;

    protected override bool OwnsSharedTables => true;

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
    }
}
