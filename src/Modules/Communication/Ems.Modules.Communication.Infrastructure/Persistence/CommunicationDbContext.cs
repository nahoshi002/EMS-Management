using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Communication.Infrastructure.Persistence;

/// <summary>
/// Schema Communication (EML). Outbox_Event cùng schema nhưng do SharedDbContext sở hữu migration từ GĐ 1 (ở đây chỉ ánh xạ, không migrate).
/// </summary>
public sealed class CommunicationDbContext(DbContextOptions<CommunicationDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services), ICommunicationDbContext
{
    public const string SchemaName = "Communication";

    public override string Schema => SchemaName;

    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<EmailTemplateVersion> EmailTemplateVersions => Set<EmailTemplateVersion>();
    public DbSet<EmailCampaign> EmailCampaigns => Set<EmailCampaign>();
    public DbSet<EmailRecipient> EmailRecipients => Set<EmailRecipient>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();
    public DbSet<EmailAttempt> EmailAttempts => Set<EmailAttempt>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ChannelMessage> ChannelMessages => Set<ChannelMessage>();
    public DbSet<MobileDevice> MobileDevices => Set<MobileDevice>();
    public DbSet<ZaloOAConnection> ZaloOAConnections => Set<ZaloOAConnection>();

    public DbSet<ZaloTemplate> ZaloTemplates => Set<ZaloTemplate>();

    public DbSet<ZaloOAFollower> ZaloOAFollowers => Set<ZaloOAFollower>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommunicationDbContext).Assembly);
}

public sealed class CommunicationDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<CommunicationDbContext>
{
    protected override string Schema => CommunicationDbContext.SchemaName;

    protected override CommunicationDbContext Create(DbContextOptions<CommunicationDbContext> options, EmsDbContextServices services) => new(options, services);
}

internal sealed partial class EmailMessageConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EmailMessage> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EmailCampaignId, x.Status });
}

internal sealed partial class EmailRecipientConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EmailRecipient> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EmailCampaignId, x.Status });
}

internal sealed partial class NotificationConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<Notification> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.UserId, x.ReadAt });
}

internal sealed partial class ChannelMessageConfiguration
{
    // Worker lấy tin đến hạn theo trạng thái + lần thử tiếp; CRM tra tin theo người liên hệ.
    partial void ConfigureCustom(EntityTypeBuilder<ChannelMessage> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.Status, x.NextAttemptAt });
        builder.HasIndex(x => new { x.CompanyId, x.ContactId });
    }
}

internal sealed partial class MobileDeviceConfiguration
{
    // Một token một dòng (đổi tài khoản trên cùng máy dùng lại dòng); Worker lọc máy đang dùng theo tài khoản.
    partial void ConfigureCustom(EntityTypeBuilder<MobileDevice> builder)
    {
        builder.HasCompanyUniqueIndex(nameof(MobileDevice.PushToken));
        builder.HasIndex(x => new { x.CompanyId, x.Status, x.UserId });
    }
}

internal sealed partial class ZaloOAConnectionConfiguration
{
    // Một kết nối Zalo OA cho mỗi công ty.
    partial void ConfigureCustom(EntityTypeBuilder<ZaloOAConnection> builder) => builder.HasIndex(x => x.CompanyId).IsUnique();
}

internal sealed partial class ZaloTemplateConfiguration
{
    // Một dòng mỗi template_id Zalo trong công ty (đồng bộ cập nhật theo mã).
    partial void ConfigureCustom(EntityTypeBuilder<ZaloTemplate> builder)
    {
        builder.HasCompanyUniqueIndex(nameof(ZaloTemplate.ZaloId));
    }
}

internal sealed partial class ZaloOAFollowerConfiguration
{
    // Một dòng mỗi người dùng Zalo trong công ty (webhook cập nhật theo user id).
    partial void ConfigureCustom(EntityTypeBuilder<ZaloOAFollower> builder) => builder.HasCompanyUniqueIndex(nameof(ZaloOAFollower.UserId));
}
