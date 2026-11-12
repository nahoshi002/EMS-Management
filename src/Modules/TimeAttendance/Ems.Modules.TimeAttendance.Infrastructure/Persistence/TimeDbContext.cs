using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence;

/// <summary>Schema Attendance (TIME): ca, phân ca, lượt gốc, công ngày, giải trình, đơn nghỉ, kỳ công.</summary>
public sealed class TimeDbContext(DbContextOptions<TimeDbContext> options, EmsDbContextServices services) : EmsDbContext(options, services), ITimeDbContext
{
    public const string SchemaName = "Attendance";

    public override string Schema => SchemaName;

    public DbSet<WorkShift> WorkShifts => Set<WorkShift>();
    public DbSet<ShiftAssignment> ShiftAssignments => Set<ShiftAssignment>();
    public DbSet<AttendanceRaw> AttendanceRaws => Set<AttendanceRaw>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<AttendanceAdjustment> AttendanceAdjustments => Set<AttendanceAdjustment>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<AttendancePeriod> AttendancePeriods => Set<AttendancePeriod>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(TimeDbContext).Assembly);
}

public sealed class TimeDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<TimeDbContext>
{
    protected override string Schema => TimeDbContext.SchemaName;

    protected override TimeDbContext Create(DbContextOptions<TimeDbContext> options, EmsDbContextServices services) => new(options, services);
}

internal sealed partial class AttendanceRawConfiguration
{
    // FR-TIME-002, BR-INT-01: (nguồn, mã sự kiện) duy nhất – nhập lại không tạo thêm lượt, hai lô song song không cùng ghi.
    partial void ConfigureCustom(EntityTypeBuilder<AttendanceRaw> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.Source, x.SourceEventId }).IsUnique();
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.OccurredAt });
    }
}

internal sealed partial class AttendanceConfiguration
{
    // Một dòng công cho mỗi nhân viên – ngày trong một phiên bản kỳ (tính song song không tạo trùng).
    partial void ConfigureCustom(EntityTypeBuilder<Attendance> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.PeriodId, x.EmployeeId, x.WorkDate }).IsUnique();
}

internal sealed partial class ShiftAssignmentConfiguration
{
    // Mỗi người một ca đang hiệu lực mỗi ngày (phân ca đã hủy không tính).
    partial void ConfigureCustom(EntityTypeBuilder<ShiftAssignment> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.WorkDate }).IsUnique().HasFilter("[Shift_Assignment_Status] = N'Planned'");
}

internal sealed partial class LeaveRequestConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<LeaveRequest> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.StartAt });
}
