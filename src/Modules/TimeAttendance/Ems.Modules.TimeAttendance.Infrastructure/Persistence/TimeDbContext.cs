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
    public DbSet<TimeClockDevice> TimeClockDevices => Set<TimeClockDevice>();
    public DbSet<TimeClockBatch> TimeClockBatches => Set<TimeClockBatch>();
    public DbSet<TimeClockEnrollment> TimeClockEnrollments => Set<TimeClockEnrollment>();
    public DbSet<WorkShiftSetting> WorkShiftSettings => Set<WorkShiftSetting>();
    public DbSet<RotationPattern> RotationPatterns => Set<RotationPattern>();
    public DbSet<StaffingRequirement> StaffingRequirements => Set<StaffingRequirement>();
    public DbSet<Roster> Rosters => Set<Roster>();
    public DbSet<RosterEntry> RosterEntries => Set<RosterEntry>();
    public DbSet<ShiftSwapRequest> ShiftSwapRequests => Set<ShiftSwapRequest>();
    public DbSet<AttendanceGeofence> AttendanceGeofences => Set<AttendanceGeofence>();
    public DbSet<MobilePunch> MobilePunches => Set<MobilePunch>();
    public DbSet<EmployeeFaceProfile> EmployeeFaceProfiles => Set<EmployeeFaceProfile>();
    public DbSet<BiometricConsent> BiometricConsents => Set<BiometricConsent>();
    public DbSet<FaceChallenge> FaceChallenges => Set<FaceChallenge>();
    public DbSet<MobilePunchFace> MobilePunchFaces => Set<MobilePunchFace>();
    public DbSet<WorkSchedule> WorkSchedules => Set<WorkSchedule>();
    public DbSet<AttendanceExtraShift> AttendanceExtraShifts => Set<AttendanceExtraShift>();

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
    partial void ConfigureCustom(EntityTypeBuilder<Attendance> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.PeriodId, x.EmployeeId, x.WorkDate }).IsUnique();
        // Bảng công theo ngày / khoảng ngày toàn công ty (danh sách, trang chủ "hôm nay") – tối ưu 2026-11-29.
        builder.HasIndex(x => new { x.CompanyId, x.WorkDate }).IncludeProperties(x => new { x.Status, x.EmployeeId });
    }
}

internal sealed partial class ShiftAssignmentConfiguration
{
    // Chốt 2026-12-11: một ngày có thể có ca chính + ca làm thêm/trực → chỉ chỉ mục tra cứu; ràng buộc "một ca chính, không chồng giờ" kiểm ở
    // tầng ứng dụng (ShiftPlanning), dưới khóa ứng dụng theo nhân viên khi phân ca.
    partial void ConfigureCustom(EntityTypeBuilder<ShiftAssignment> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.WorkDate }).HasFilter("[Shift_Assignment_Status] = N'Planned'");
}

internal sealed partial class LeaveRequestConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<LeaveRequest> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.StartAt });
        // "Đang nghỉ hôm nay" toàn công ty, người duyệt vắng (đơn đã duyệt phủ ngày) – tối ưu 2026-11-29.
        builder.HasIndex(x => new { x.CompanyId, x.Status, x.StartAt }).IncludeProperties(x => new { x.EndAt, x.EmployeeId });
    }
}

internal sealed partial class TimeClockDeviceConfiguration
{
    // Máy không gửi mã công ty: số serial duy nhất toàn hệ thống (kiểm cả ở tầng ứng dụng).
    partial void ConfigureCustom(EntityTypeBuilder<TimeClockDevice> builder) => builder.HasIndex(x => x.SerialNumber).IsUnique();
}

internal sealed partial class TimeClockBatchConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<TimeClockBatch> builder) => builder.HasIndex(x => new { x.CompanyId, x.TimeClockDeviceId, x.ReceivedAt });
}

internal sealed partial class TimeClockEnrollmentConfiguration
{
    // Một PIN đang dùng – một nhân viên; một nhân viên – một PIN đang dùng (hai lệnh gán song song → một bên 409).
    partial void ConfigureCustom(EntityTypeBuilder<TimeClockEnrollment> builder)
    {
        builder.HasCompanyUniqueIndex(nameof(TimeClockEnrollment.PIN)).HasFilter("[Time_Clock_Enrollment_Status] = N'Active'");
        builder.HasCompanyUniqueIndex(nameof(TimeClockEnrollment.EmployeeId)).HasFilter("[Time_Clock_Enrollment_Status] = N'Active'");
    }
}

internal sealed partial class WorkShiftSettingConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<WorkShiftSetting> builder) => builder.HasCompanyUniqueIndex(nameof(WorkShiftSetting.WorkShiftId));
}

internal sealed partial class RotationPatternConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<RotationPattern> builder) => builder.HasCompanyUniqueIndex(nameof(RotationPattern.Code));
}

internal sealed partial class RosterConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<Roster> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.DepartmentId, x.StartDate, x.VersionNumber }).IsUnique();
}

internal sealed partial class RosterEntryConfiguration
{
    // Một ô mỗi người mỗi ngày trong một bảng.
    partial void ConfigureCustom(EntityTypeBuilder<RosterEntry> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.RosterId, x.EmployeeId, x.WorkDate }).IsUnique().HasFilter("[Roster_Entry_Status] = N'Active'");
}

internal sealed partial class ShiftSwapRequestConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<ShiftSwapRequest> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.RequesterEmployeeId });
        builder.HasIndex(x => new { x.CompanyId, x.CounterpartEmployeeId });
    }
}

internal sealed partial class AttendanceGeofenceConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<AttendanceGeofence> builder) => builder.HasCompanyUniqueIndex(nameof(AttendanceGeofence.Code));
}

internal sealed partial class MobilePunchConfiguration
{
    // App gửi lại cùng lượt (mất mạng) → trả lượt đã có; danh sách chờ duyệt lọc theo trạng thái.
    partial void ConfigureCustom(EntityTypeBuilder<MobilePunch> builder)
    {
        builder.HasCompanyUniqueIndex(nameof(MobilePunch.ClientEventId));
        builder.HasIndex(x => new { x.CompanyId, x.Status, x.OccurredAt });
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.OccurredAt });
    }
}

// Chấm công khuôn mặt (bước 5, 2026-12-06).
internal sealed partial class EmployeeFaceProfileConfiguration
{
    // Mẫu đang dùng / chờ duyệt của một nhân viên.
    partial void ConfigureCustom(EntityTypeBuilder<EmployeeFaceProfile> builder) => builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Status });
}

internal sealed partial class BiometricConsentConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<BiometricConsent> builder) => builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.At });
}

internal sealed partial class FaceChallengeConfiguration
{
    // Mỗi mã thử thách dùng một lần.
    partial void ConfigureCustom(EntityTypeBuilder<FaceChallenge> builder) => builder.HasIndex(x => x.Nonce).IsUnique();
}

internal sealed partial class MobilePunchFaceConfiguration
{
    // 1–1 với lượt chấm.
    partial void ConfigureCustom(EntityTypeBuilder<MobilePunchFace> builder) => builder.HasIndex(x => x.MobilePunchId).IsUnique();
}

internal sealed partial class AttendanceExtraShiftConfiguration
{
    // 1–1 với ngày công.
    partial void ConfigureCustom(EntityTypeBuilder<AttendanceExtraShift> builder) => builder.HasIndex(x => x.AttendanceId).IsUnique();
}

internal sealed partial class WorkScheduleConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<WorkSchedule> builder) => builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.EffectiveFrom });
}
