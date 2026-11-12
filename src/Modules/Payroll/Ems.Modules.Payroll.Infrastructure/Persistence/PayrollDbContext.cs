using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Payroll.Application;
using Ems.Modules.Payroll.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Payroll.Infrastructure.Persistence;
/// <summary>Schema Payroll (PAY): chính sách, kỳ lương, dòng lương, điều chỉnh, lô chi.</summary>
public sealed class PayrollDbContext(DbContextOptions<PayrollDbContext> options, EmsDbContextServices services) : EmsDbContext(options, services), IPayrollDbContext
{
    public const string SchemaName = "Payroll";

    public override string Schema => SchemaName;

    public DbSet<SalaryPolicy> SalaryPolicies => Set<SalaryPolicy>();
    public DbSet<PayrollPeriod> PayrollPeriods => Set<PayrollPeriod>();
    public DbSet<PayrollLine> PayrollLines => Set<PayrollLine>();
    public DbSet<PayrollAdjustment> PayrollAdjustments => Set<PayrollAdjustment>();
    public DbSet<PaymentBatch> PaymentBatches => Set<PaymentBatch>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(PayrollDbContext).Assembly);
}

public sealed class PayrollDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<PayrollDbContext>
{
    protected override string Schema => PayrollDbContext.SchemaName;

    protected override PayrollDbContext Create(DbContextOptions<PayrollDbContext> options, EmsDbContextServices services) => new(options, services);
}

internal sealed partial class PayrollLineConfiguration
{
    // Một dòng lương mỗi nhân viên trong một kỳ (tính song song không tạo trùng).
    partial void ConfigureCustom(EntityTypeBuilder<PayrollLine> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.PayrollPeriodId, x.EmployeeId }).IsUnique();
}

internal sealed partial class PaymentBatchConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<PaymentBatch> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
}
