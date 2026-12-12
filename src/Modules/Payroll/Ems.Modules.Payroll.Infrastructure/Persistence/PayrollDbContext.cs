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
    public DbSet<BankFileTemplate> BankFileTemplates => Set<BankFileTemplate>();
    public DbSet<PaymentBatchFile> PaymentBatchFiles => Set<PaymentBatchFile>();
    public DbSet<BankTransferOrder> BankTransferOrders => Set<BankTransferOrder>();
    public DbSet<BankTransferLine> BankTransferLines => Set<BankTransferLine>();
    public DbSet<PaymentBatchLine> PaymentBatchLines => Set<PaymentBatchLine>();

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

/// <summary>Bước 7 (2026-12-06): mã tham chiếu gửi ngân hàng duy nhất (chống gửi trùng); tìm lệnh/dòng theo lô và trạng thái.</summary>
internal sealed partial class BankTransferOrderConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<BankTransferOrder> builder)
    {
        builder.HasIndex(x => x.ClientReference).IsUnique();
        builder.HasIndex(x => new { x.CompanyId, x.PaymentBatchId, x.BankCode, x.Status });
        builder.HasIndex(x => new { x.Status, x.CompanyId });
    }
}

internal sealed partial class BankTransferLineConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<BankTransferLine> builder) =>
        builder.HasIndex(x => new { x.BankTransferOrderId, x.Status });
}

/// <summary>Rà soát A1 (2026-12-12): một dòng lương có một dòng chi trong mỗi lô; tìm phần đã chi theo dòng lương và trạng thái.</summary>
internal sealed partial class PaymentBatchLineConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<PaymentBatchLine> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.PaymentBatchId, x.PayrollLineId }).IsUnique();
        builder.HasIndex(x => new { x.CompanyId, x.PayrollLineId, x.Status });
    }
}

internal sealed partial class PaymentBatchFileConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<PaymentBatchFile> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.PaymentBatchId });
}
