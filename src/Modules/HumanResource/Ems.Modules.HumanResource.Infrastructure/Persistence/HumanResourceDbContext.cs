using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.HumanResource.Infrastructure.Persistence;

public sealed class HumanResourceDbContext(DbContextOptions<HumanResourceDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services), IHumanResourceDbContext
{
    public const string SchemaName = "Human_Resource";

    public override string Schema => SchemaName;

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeAssignment> EmployeeAssignments => Set<EmployeeAssignment>();
    public DbSet<EmployeeContract> EmployeeContracts => Set<EmployeeContract>();
    public DbSet<EmployeeDecision> EmployeeDecisions => Set<EmployeeDecision>();
    public DbSet<EmployeeEvaluation> EmployeeEvaluations => Set<EmployeeEvaluation>();
    public DbSet<OffboardingTask> OffboardingTasks => Set<OffboardingTask>();
    public DbSet<CredentialType> CredentialTypes => Set<CredentialType>();
    public DbSet<EmployeeCredential> EmployeeCredentials => Set<EmployeeCredential>();
    public DbSet<EmployeeCredentialVerification> EmployeeCredentialVerifications => Set<EmployeeCredentialVerification>();
    public DbSet<EmployeeCredentialRenewal> EmployeeCredentialRenewals => Set<EmployeeCredentialRenewal>();
    public DbSet<PositionRequirement> PositionRequirements => Set<PositionRequirement>();

    public DbSet<EmployeeProbation> EmployeeProbations => Set<EmployeeProbation>();

    public DbSet<OnboardingTask> OnboardingTasks => Set<OnboardingTask>();

    public DbSet<EmployeeChangeRequest> EmployeeChangeRequests => Set<EmployeeChangeRequest>();
    public DbSet<EmployeePhoto> EmployeePhotos => Set<EmployeePhoto>();
    public DbSet<EmployeeIdentityCheck> EmployeeIdentityChecks => Set<EmployeeIdentityCheck>();
    public DbSet<EmployeeBankAccount> EmployeeBankAccounts => Set<EmployeeBankAccount>();
    public DbSet<EmployeeHiringTask> EmployeeHiringTasks => Set<EmployeeHiringTask>();
    public DbSet<OffboardingClosure> OffboardingClosures => Set<OffboardingClosure>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HumanResourceDbContext).Assembly);
}

public sealed class HumanResourceDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<HumanResourceDbContext>
{
    protected override string Schema => HumanResourceDbContext.SchemaName;

    protected override HumanResourceDbContext Create(DbContextOptions<HumanResourceDbContext> options, EmsDbContextServices services) =>
        new(options, services);
}

// Phần viết tay bổ sung cho cấu hình sinh trong Generated/.

internal sealed partial class EmployeeAssignmentConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeAssignment> builder)
    {
        builder.Ignore(x => x.Period);
        // Tra cứu phân công theo nhân viên và ngày (FR-HR-004, BR-HR-01).
        builder.HasIndex(x => new { x.EmployeeId, x.EffectiveFrom });
    }
}

internal sealed partial class EmployeeCredentialRenewalConfiguration
{
    // FR-CER-005: mỗi hồ sơ chỉ được gia hạn một lần (một hồ sơ kế tiếp); hai lệnh gia hạn song song → một bên 409.
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeCredentialRenewal> builder) =>
        builder.HasCompanyUniqueIndex(nameof(EmployeeCredentialRenewal.PreviousCredentialId));
}

internal sealed partial class EmployeeEvaluationConfiguration
{
    // FR-HR-005: tra đánh giá theo nhân viên và kỳ (chặn trùng kỳ ở use case – kỳ đã hủy được mở lại).
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeEvaluation> builder) => builder.HasIndex(x => new { x.EmployeeId, x.Period });
}

internal sealed partial class EmployeeCredentialConfiguration
{
    // Ma trận đáp ứng (FR-CER-006) tra theo nhân viên + loại; nhắc hạn tra theo ngày hết hạn.
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeCredential> builder)
    {
        builder.HasIndex(x => new { x.EmployeeId, x.CredentialTypeId });
        builder.HasIndex(x => x.ValidTo);
    }
}
internal sealed partial class EmployeePhotoConfiguration
{
    // Ảnh đại diện: tối đa một ảnh đang dùng mỗi nhân viên – hai lần tải song song thì một bên lỗi ghi (không sinh hai ảnh Active).
    partial void ConfigureCustom(EntityTypeBuilder<EmployeePhoto> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId }).IsUnique().HasFilter("[Employee_Photo_Status] = N'Active'");
}

/// <summary>Xác thực CCCD (2026-12-06): một lần xác thực cho mỗi đề nghị đi kèm.</summary>
internal sealed partial class EmployeeIdentityCheckConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeIdentityCheck> builder)
    {
        builder.HasIndex(x => x.EmployeeChangeRequestId).IsUnique();
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Status });
    }
}

/// <summary>C2: mỗi nhân viên một việc tiếp nhận mỗi loại – Outbox giao lại hoặc duyệt cả hồ sơ lẫn hợp đồng không sinh trùng.</summary>
internal sealed partial class EmployeeHiringTaskConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeHiringTask> builder)
    {
        builder.HasCompanyUniqueIndex(nameof(EmployeeHiringTask.EmployeeId), nameof(EmployeeHiringTask.Type));
        builder.HasIndex(x => new { x.CompanyId, x.OwnerUserId, x.Status });
    }
}

/// <summary>C3: mỗi quyết định nghỉ việc đóng hồ sơ một lần; hai lệnh đóng song song → một bên lỗi ghi.</summary>
internal sealed partial class OffboardingClosureConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<OffboardingClosure> builder) =>
        builder.HasCompanyUniqueIndex(nameof(OffboardingClosure.EmployeeDecisionId));
}

/// <summary>Tài khoản nhận lương (bước 7): mỗi đề nghị một tài khoản; tìm tài khoản đang dùng theo nhân viên.</summary>
internal sealed partial class EmployeeBankAccountConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeBankAccount> builder)
    {
        builder.HasIndex(x => x.EmployeeChangeRequestId).IsUnique();
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Status });
    }
}
