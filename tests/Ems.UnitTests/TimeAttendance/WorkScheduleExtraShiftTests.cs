using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Rosters;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>
/// Chốt 2026-12-11: lịch làm việc cố định theo tuần (gán đồng loạt, tự sinh phân ca), ca làm thêm/trực bổ sung cùng ngày (không cần duyệt), nhận diện
/// lượt khi ca sát nhau. Đồng hồ 10/11/2026; 1/11/2026 là Chủ nhật, 2/11 thứ Hai; 20/11 là ngày lễ trong cấu hình.
/// </summary>
public sealed class WorkScheduleExtraShiftTests : IDisposable
{
    private readonly TestApp _app = new(configure: s => s.Configure<TimeOptions>(o =>
    {
        o.RuleSets.Add(new RuleSetOptions { Version = "TIME-1", EffectiveFrom = new DateOnly(2020, 1, 1), LateGraceMinutes = 5, EarlyGraceMinutes = 5 });
        o.Rostering.Holidays.Add(new DateOnly(2026, 11, 20));
    }));

    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    private static DateTimeOffset T(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, Vn);

    private static DateOnly D(int day) => new(2026, 11, day);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    public void Dispose() => _app.Dispose();

    private async Task<Guid> Employee(string code) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;

    private async Task<Guid> Shift(string code, int start, int end, string kind = "Work", bool overnight = false, int breakMinutes = 0, int startMinute = 0,
        int endMinute = 0)
    {
        var id = (await _app.Send(new CreateWorkShiftCommand(code, code, new TimeOnly(start, startMinute), new TimeOnly(end, endMinute), overnight,
            breakMinutes))).Value.Id;
        if (kind != "Work") Assert.True((await _app.Send(new SaveShiftSettingCommand(id, kind, overnight, 0))).IsSuccess);
        return id;
    }

    private async Task<Guid> Pattern(string code, params string?[] days) =>
        (await _app.Send(new CreateRotationPatternCommand(code, code, days))).Value.Pattern.Id;

    private Task Punch(string employeeCode, params (string Id, DateTimeOffset At)[] events) =>
        _app.Send(new ImportAttendanceRawCommand("MAY-01", events.Select(e => new RawPunchRequest(employeeCode, e.Id, e.At, null)).ToList()));

    private async Task<AttendancePeriodDto> Period() => (await _app.Send(new CreateAttendancePeriodCommand("2026-11", D(1), D(30)))).Value;

    private Task<List<ShiftAssignment>> Planned(Guid employee) => _app.Time(db => db.ShiftAssignments
        .Where(a => a.EmployeeId == employee && a.Status == ShiftAssignmentStatus.Planned).OrderBy(a => a.WorkDate).ToListAsync());

    private async Task<(Guid Unit, Guid Position)> Department(string code)
    {
        var unit = (await _app.Send(new CreateDepartmentCommand(code, $"Khoa {code}", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, $"DD{code}", "Điều dưỡng", 5, null))).Value.Id;
        return (unit, position);
    }

    private async Task<Guid> Member(string code, (Guid Unit, Guid Position) department)
    {
        var id = await Employee(code);
        await _app.Send(new CreateAssignmentCommand(id, department.Position, department.Unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", id);
        return id;
    }

    // ---- ① Lịch cố định ----

    [Fact]
    public async Task Fixed_schedule_for_a_department_generates_weekday_shifts_skipping_holidays_existing_main_shifts_and_cancelled_days()
    {
        var hc = await Shift("HC", 8, 17, breakMinutes: 60);
        var ca2 = await Shift("CA2", 13, 21);
        var week = await Pattern("T2-T6", "HC", "HC", "HC", "HC", "HC", null, null);
        var dept = await Department("KN");
        var a = await Member("NV01", dept);
        var b = await Member("NV02", dept);
        await _app.Send(new AssignShiftsCommand([a], ca2, D(3), D(3))); // ca chính phân tay có trước → giữ nguyên

        var batch = await _app.Send(new AssignWorkScheduleCommand(null, dept.Unit, week, D(3), D(15)));
        Assert.True(batch.IsSuccess, batch.IsFailure ? batch.Error.Code : null);
        Assert.Equal(2, batch.Value.Schedules.Count);
        // 3/11 (thứ Ba) – 15/11: thứ Hai–Sáu = 3,4,5,6,9,10,11,12,13 → 9 ngày × 2 người, trừ 3/11 của NV01 đã có ca chính.
        Assert.Equal((17, 1), (batch.Value.Generated.Created, batch.Value.Generated.SkippedExisting));
        var mine = await Planned(a);
        Assert.Equal([D(3), D(4), D(5), D(6), D(9), D(10), D(11), D(12), D(13)], mine.Select(x => x.WorkDate));
        Assert.Equal(ca2, mine[0].WorkShiftId);
        Assert.All(mine.Skip(1), x => Assert.Equal(hc, x.WorkShiftId));

        // Hủy tay một ca sinh ra → sinh lại không tạo lại; ngày lễ 20/11 không sinh.
        var cancelled = mine.Single(x => x.WorkDate == D(5));
        Assert.True((await _app.Send(new CancelShiftAssignmentCommand(cancelled.Id, cancelled.RowVersion))).IsSuccess);
        var again = (await _app.Send(new GenerateScheduledShiftsCommand(D(1), D(15)))).Value;
        Assert.Equal(0, again.Created);
        Assert.DoesNotContain(D(5), (await Planned(a)).Select(x => x.WorkDate));

        var c = await Member("NV03", dept);
        var later = (await _app.Send(new AssignWorkScheduleCommand([c], null, week, D(16), null))).Value.Generated;
        Assert.Equal(1, later.SkippedHoliday);
        Assert.DoesNotContain(D(20), (await Planned(c)).Select(x => x.WorkDate));
        Assert.Contains(D(19), (await Planned(c)).Select(x => x.WorkDate));

        // Hai lịch của cùng người chồng hiệu lực → chặn; kết thúc lịch cũ thì gán được.
        Assert.Equal("TIME_WORK_SCHEDULE_OVERLAP", (await _app.Send(new AssignWorkScheduleCommand([a], null, week, D(10), D(20)))).Error.Code);
        var old = (await _app.Send(new ListWorkSchedulesQuery(a))).Value.Single();
        var ended = await _app.Send(new EndWorkScheduleCommand(old.Schedule.Id, V(old.RowVersion), D(15)));
        Assert.Equal(("Ended", D(15)), (ended.Value.Status, ended.Value.EffectiveTo));
        Assert.True((await _app.Send(new AssignWorkScheduleCommand([a], null, week, D(16), null))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AssignWorkScheduleCommand([b], null, week, D(16), D(15)))).Error.Type);
    }

    [Fact]
    public async Task Fixed_schedule_respects_scope_skips_locked_periods_and_is_generated_before_calculation()
    {
        var hc = await Shift("HC", 8, 17, breakMinutes: 60);
        var week = await Pattern("T2-T6", "HC", "HC", "HC", "HC", "HC", null, null);
        var dept = await Department("KN");
        var inside = await Member("NV01", dept);
        var outside = await Employee("NV02");

        // Người ngoài phạm vi quyền phân ca → không thấy (404), không tạo lịch.
        _app.Permissions.Scopes[TimePermissions.ShiftAssignmentManage] = [new PermissionScope(ScopeTypes.Department, dept.Unit)];
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new AssignWorkScheduleCommand([inside, outside], null, week, D(2), D(6)))).Error.Type);
        Assert.Equal(0, await _app.Time(db => db.WorkSchedules.CountAsync()));
        _app.Permissions.Scopes.Remove(TimePermissions.ShiftAssignmentManage);

        // Lịch ghi thẳng (chưa sinh phân ca) → tính công tự sinh trước.
        await _app.Time(async db =>
        {
            db.WorkSchedules.Add(WorkSchedule.Create(_app.User.CompanyId, inside, week, D(2), null));
            return await db.SaveChangesAsync();
        });
        var period = await Period();
        await Punch("NV01", ("1", T(2, 8)), ("2", T(2, 17)));
        var result = (await _app.Send(new CalculateAttendancePeriodCommand(period.Id, null))).Value;
        Assert.True(result.Created >= 20);
        var monday = await _app.Time(db => db.Attendances.SingleAsync(x => x.EmployeeId == inside && x.WorkDate == D(2)));
        Assert.Equal((AttendanceStatus.Present, 480), (monday.Status, monday.WorkedMinutes));

        // Kỳ đã khóa → không sinh vào ngày của kỳ.
        var current = (await _app.Send(new ListAttendancePeriodsQuery("2026-11"))).Value.Single();
        await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(current.RowVersion)));
        var newcomer = await Member("NV03", dept);
        var locked = (await _app.Send(new AssignWorkScheduleCommand([newcomer], null, week, D(23), D(30)))).Value.Generated;
        Assert.Equal((0, 6), (locked.Created, locked.SkippedLocked)); // 23–27 và 30/11
        Assert.Empty(await Planned(newcomer));
        Assert.All(await Planned(inside), x => Assert.Equal(hc, x.WorkShiftId));
    }

    // ---- ② Ca bổ sung ----

    [Fact]
    public async Task One_main_shift_per_day_plus_non_overlapping_overtime_and_duty_shifts_by_a_department_scheduler()
    {
        var hc = await Shift("HC", 8, 17, breakMinutes: 60);
        var ca2 = await Shift("CA2", 13, 21);
        var lt = await Shift("LT", 17, 20, "Overtime", startMinute: 30);
        var early = await Shift("LT-SOM", 16, 19, "Overtime");
        var tr = await Shift("TR", 20, 7, "Duty", overnight: true);
        var dept = await Department("KN");
        var nurse = await Member("NV01", dept);
        var other = await Employee("NV02");

        Assert.True((await _app.Send(new AssignShiftsCommand([nurse], hc, D(2), D(2)))).IsSuccess);
        Assert.Equal("TIME_SHIFT_ASSIGNMENT_EXISTS", (await _app.Send(new AssignShiftsCommand([nurse], ca2, D(2), D(2)))).Error.Code);
        Assert.Equal("TIME_SHIFT_OVERLAP", (await _app.Send(new AssignShiftsCommand([nurse], early, D(2), D(2)))).Error.Code);

        // Khoa chỉ có quyền phân ca (không có quyền xem công): phân ca bổ sung trong khoa được, ngoài khoa thì không.
        _app.Permissions.AllowAll = false;
        _app.Permissions.Scopes[TimePermissions.ShiftAssignmentManage] = [new PermissionScope(ScopeTypes.Department, dept.Unit)];
        Assert.True((await _app.Send(new AssignShiftsCommand([nurse], lt, D(2), D(2)))).IsSuccess);
        Assert.True((await _app.Send(new AssignShiftsCommand([nurse], tr, D(2), D(2)))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new AssignShiftsCommand([other], lt, D(2), D(2)))).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetAttendanceGridQuery(null, null, null, null, From: D(2), To: D(2)))).Error.Type);
        _app.Permissions.AllowAll = true;
        _app.Permissions.Scopes.Clear();

        // Trực qua đêm 20:00 → 07:00 hôm sau chồng với ca 06:00 hôm sau.
        var morning = await Shift("SANG", 6, 12);
        Assert.Equal("TIME_SHIFT_OVERLAP", (await _app.Send(new AssignShiftsCommand([nurse], morning, D(3), D(3)))).Error.Code);
        Assert.Equal(3, (await Planned(nurse)).Count(x => x.WorkDate == D(2)));

        // Kỳ đã khóa → chặn như phân ca thường.
        var period = await Period();
        await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(period.RowVersion)));
        Assert.Equal("TIME_PERIOD_NOT_OPEN", (await _app.Send(new AssignShiftsCommand([nurse], lt, D(4), D(4)))).Error.Code);
    }

    // ---- ③ Nhận diện lượt + tính công ----

    [Fact]
    public async Task Adjacent_overtime_shift_shares_the_boundary_punch_and_its_minutes_become_approved_overtime()
    {
        var hc = await Shift("HC", 8, 17, breakMinutes: 60);
        var lt = await Shift("LT", 17, 20, "Overtime", startMinute: 15, endMinute: 15); // 17:15–20:15, cách 15 phút
        var a = await Employee("NV01");
        var b = await Employee("NV02");
        var c = await Employee("NV03");
        await _app.Send(new AssignShiftsCommand([a, b, c], hc, D(2), D(2)));
        await _app.Send(new AssignShiftsCommand([a, b, c], lt, D(2), D(2)));
        await Punch("NV01", ("a1", T(2, 8)), ("a2", T(2, 17, 10)), ("a3", T(2, 20, 15)));                 // một lượt ở ranh giới
        await Punch("NV02", ("b1", T(2, 8)), ("b2", T(2, 17, 5)), ("b3", T(2, 17, 20)), ("b4", T(2, 20, 15))); // hai lượt
        await Punch("NV03", ("c1", T(2, 8)), ("c2", T(2, 17)));                                           // vắng ca làm thêm
        var period = await Period();
        await _app.Send(new CalculateAttendancePeriodCommand(period.Id, null));

        var rows = await _app.Time(db => db.Attendances.Where(x => x.WorkDate == D(2)).ToListAsync());
        Assert.Equal(3, rows.Count); // một dòng công mỗi người mỗi ngày
        var dayA = rows.Single(x => x.EmployeeId == a);
        Assert.Equal((AttendanceStatus.Present, 480, 180), (dayA.Status, dayA.WorkedMinutes, dayA.ApprovedOvertimeMinutes));
        var dayB = rows.Single(x => x.EmployeeId == b);
        Assert.Equal((AttendanceStatus.Present, 480, 175), (dayB.Status, dayB.WorkedMinutes, dayB.ApprovedOvertimeMinutes));
        var dayC = rows.Single(x => x.EmployeeId == c);
        Assert.Equal((AttendanceStatus.Present, 480, 0), (dayC.Status, dayC.WorkedMinutes, dayC.ApprovedOvertimeMinutes));

        var extra = await _app.Time(db => db.AttendanceExtraShifts.SingleAsync(x => x.AttendanceId == dayA.Id));
        Assert.Equal((180, false, "LT"), (extra.OvertimeMinutes, extra.OvertimeOnly, extra.Codes));

        var detail = (await _app.Send(new GetAttendanceQuery(dayB.Id))).Value;
        var ot = Assert.Single(detail.ExtraShifts);
        Assert.Equal(("Overtime", "LT", 175, T(2, 17, 20), T(2, 20, 15)), (ot.Kind, ot.Code, ot.WorkedMinutes, ot.ClockIn, ot.ClockOut));
        Assert.Equal("Work", detail.ShiftKind);

        var grid = (await _app.Send(new GetAttendanceGridQuery(period.Id, null, null, null))).Value;
        Assert.Equal("X+", AttendanceGridDocument.SymbolOf(grid.Rows.Single(r => r.EmployeeId == a).Days.Single()));
    }

    [Fact]
    public async Task Overnight_duty_after_main_shift_is_recorded_separately_and_a_duty_only_or_overtime_only_day_still_has_a_row()
    {
        var hc = await Shift("HC", 8, 17, breakMinutes: 60);
        var tr = await Shift("TR", 17, 7, "Duty", overnight: true);
        var lt = await Shift("LT", 8, 11, "Overtime");
        var a = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([a], hc, D(2), D(2)));
        await _app.Send(new AssignShiftsCommand([a], tr, D(2), D(2)));
        await _app.Send(new AssignShiftsCommand([a], tr, D(8), D(8))); // Chủ nhật chỉ có ca trực
        await _app.Send(new AssignShiftsCommand([a], lt, D(7), D(7))); // thứ Bảy chỉ có ca làm thêm
        await Punch("NV01", ("1", T(2, 8)), ("2", T(2, 17)), ("3", T(3, 7)), ("4", T(7, 8)), ("5", T(7, 11)), ("6", T(8, 17)), ("7", T(9, 7)));
        var period = await Period();
        await _app.Send(new CalculateAttendancePeriodCommand(period.Id, null));

        var monday = await _app.Time(db => db.Attendances.SingleAsync(x => x.EmployeeId == a && x.WorkDate == D(2)));
        Assert.Equal((AttendanceStatus.Present, 480, 0), (monday.Status, monday.WorkedMinutes, monday.ApprovedOvertimeMinutes));
        var duty = await _app.Time(db => db.AttendanceExtraShifts.SingleAsync(x => x.AttendanceId == monday.Id));
        Assert.Equal((1, 840), (duty.DutyCount, duty.DutyMinutes)); // trực ghi riêng, không vào giờ công/làm thêm

        var sunday = await _app.Time(db => db.Attendances.SingleAsync(x => x.EmployeeId == a && x.WorkDate == D(8)));
        Assert.Equal((AttendanceStatus.Present, 840), (sunday.Status, sunday.WorkedMinutes)); // ngày chỉ có ca trực: như trước
        Assert.Equal((1, 840), await _app.Time(db => db.AttendanceExtraShifts.Where(x => x.AttendanceId == sunday.Id)
            .Select(x => ValueTuple.Create(x.DutyCount, x.DutyMinutes)).SingleAsync()));

        var saturday = await _app.Time(db => db.Attendances.SingleAsync(x => x.EmployeeId == a && x.WorkDate == D(7)));
        Assert.Equal((0, 180), (saturday.WorkedMinutes, saturday.ApprovedOvertimeMinutes));
        Assert.True(await _app.Time(db => db.AttendanceExtraShifts.Where(x => x.AttendanceId == saturday.Id).Select(x => x.OvertimeOnly).SingleAsync()));

        // Lương: ngày chỉ có ca làm thêm không là ngày công hưởng lương.
        var current = (await _app.Send(new ListAttendancePeriodsQuery("2026-11"))).Value.Single();
        await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(current.RowVersion)));
        var locked = await _app.WithScope(sp => sp.GetRequiredService<IAttendanceModuleApi>().GetLockedPeriodAsync("2026-11"));
        Assert.Equal((LockedAttendanceRow.OvertimeOnlyStatus, 180), locked!.Rows.Where(r => r.WorkDate == D(7))
            .Select(r => (r.Status, r.ApprovedOvertimeMinutes)).Single());
        Assert.Equal("Present", locked.Rows.Single(r => r.WorkDate == D(2)).Status);
    }
}
