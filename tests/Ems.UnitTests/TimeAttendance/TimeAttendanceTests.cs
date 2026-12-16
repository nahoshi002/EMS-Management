using System.Text;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Platform.Application.Exports;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Leaves;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>TIME FR-TIME-001..008 qua pipeline thật. Đồng hồ 10/11/2026 10:00 giờ VN; kỳ công 11/2026.</summary>
public sealed class TimeAttendanceTests : IDisposable
{
    private readonly TestApp _app = new(configure: s => s.Configure<TimeOptions>(o =>
    {
        o.RuleSets.Add(new RuleSetOptions { Version = "TIME-1", EffectiveFrom = new DateOnly(2020, 1, 1), LateGraceMinutes = 5, EarlyGraceMinutes = 5 });
        o.RuleSets.Add(new RuleSetOptions { Version = "TIME-2", EffectiveFrom = new DateOnly(2026, 11, 6), LateGraceMinutes = 30, EarlyGraceMinutes = 30 });
        o.LeaveTypes.Add(new LeaveTypeOptions { Code = "Annual", AnnualDays = 2 });
        o.LeaveTypes.Add(new LeaveTypeOptions { Code = "Unpaid" });
    }));

    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    private static DateTimeOffset T(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, Vn);

    private static DateOnly D(int day) => new(2026, 11, day);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task<Guid> Employee(string code) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;

    private async Task<Guid> Shift(string code = "HC", int start = 8, int end = 17, bool overnight = false, int breakMinutes = 60) =>
        (await _app.Send(new CreateWorkShiftCommand(code, code, new TimeOnly(start, 0), new TimeOnly(end, 0), overnight, breakMinutes))).Value.Id;

    private async Task<AttendancePeriodDto> Period() => (await _app.Send(new CreateAttendancePeriodCommand("2026-11", D(1), D(30)))).Value;

    private Task<Result<RawImportResultDto>> Punch(string employeeCode, params (string Id, DateTimeOffset At)[] events) =>
        _app.Send(new ImportAttendanceRawCommand("MAY-01", events.Select(e => new RawPunchRequest(employeeCode, e.Id, e.At, null)).ToList()));

    private async Task<CalculationResultDto> Calculate(Guid period) => (await _app.Send(new CalculateAttendancePeriodCommand(period, null))).Value;

    private Task<Attendance> Day(Guid employee, int day) => _app.Time(db => db.Attendances.OrderByDescending(a => a.CreatedAt)
        .FirstAsync(a => a.EmployeeId == employee && a.WorkDate == D(day)));

    // ---- Lượt gốc ----

    [Fact]
    public async Task FR_TIME_002_reimport_does_not_add_punches_and_changed_content_is_a_conflict()
    {
        await Employee("NV01");
        var first = (await Punch("NV01", ("E1", T(10, 8)), ("E2", T(10, 17)))).Value;
        var again = (await Punch("NV01", ("E1", T(10, 8)), ("E2", T(10, 17)))).Value;
        var changed = (await Punch("NV01", ("E1", T(10, 9)))).Value;
        var unknown = (await Punch("NV99", ("E3", T(10, 9)))).Value;

        Assert.Equal((2, 0), (first.Created, first.Duplicates));
        Assert.Equal((0, 2), (again.Created, again.Duplicates));
        Assert.Equal("E1", Assert.Single(changed.Conflicts).SourceEventId);
        Assert.Single(unknown.Errors);
        Assert.Equal(T(10, 8), (await _app.Time(db => db.AttendanceRaws.SingleAsync(r => r.SourceEventId == "E1"))).OccurredAt); // không ghi đè
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Import_Conflict")));
    }

    [Fact]
    public async Task FR_TIME_002_csv_import_type_uses_same_dedup_rules()
    {
        await Employee("NV01");
        var handler = await _app.WithScope(sp => Task.FromResult(sp.GetServices<IImportHandler>().Single(h => h.ImportType == "Attendance_Raw")));
        Assert.Equal(TimePermissions.RawImport, handler.RequiredPermission);
        var rows = new List<ImportRow>
        {
            new(2, new Dictionary<string, string?> { ["Employee_Code"] = "NV01", ["Attendance_Raw_Source"] = "TEP", ["Attendance_Raw_Source_Event_ID"] = "1",
                ["Attendance_Raw_Occurred_At"] = "2026-11-10T08:00:00+07:00" }),
            new(3, new Dictionary<string, string?> { ["Employee_Code"] = "NV01", ["Attendance_Raw_Source"] = "TEP", ["Attendance_Raw_Source_Event_ID"] = "2",
                ["Attendance_Raw_Occurred_At"] = "10/11/2026" }),
        };

        var result = await _app.WithScope(sp => sp.GetServices<IImportHandler>().Single(h => h.ImportType == "Attendance_Raw").ImportAsync(rows));

        Assert.True(result[0].IsValid);
        Assert.False(result[1].IsValid); // thiếu múi giờ
        Assert.Equal(1, await _app.Time(db => db.AttendanceRaws.CountAsync()));
    }

    // ---- Tính công ----

    [Fact]
    public async Task UAT_X_020_overnight_shift_is_one_attendance_on_its_start_date_and_recalculation_is_stable()
    {
        var e = await Employee("NV01");
        var night = await Shift("DEM", 22, 6, overnight: true, breakMinutes: 30);
        await _app.Send(new AssignShiftsCommand([e], night, D(9), D(9)));
        var period = await Period();
        await Punch("NV01", ("A", T(9, 21, 57)), ("B", T(10, 6, 3)));

        var first = await Calculate(period.Id);
        var day = await Day(e, 9);
        Assert.Equal((1, AttendanceStatus.Present, 450, "TIME-2"), (first.Created, day.Status, day.WorkedMinutes, day.RuleVersion)); // TIME-2 hiệu lực từ 06/11
        Assert.False(await _app.Time(db => db.Attendances.AnyAsync(a => a.WorkDate == D(10))));

        var again = await Calculate(period.Id);
        Assert.Equal((0, 1), (again.Created, again.Recalculated));
        Assert.Equal(450, (await Day(e, 9)).WorkedMinutes);
    }

    [Fact]
    public async Task FR_TIME_003_rule_version_by_date_and_kept_on_recalculation()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(5), D(6)));
        var period = await Period();
        await Punch("NV01", ("1", T(5, 8, 20)), ("2", T(5, 17)), ("3", T(6, 8, 20)), ("4", T(6, 17)));

        await Calculate(period.Id);

        Assert.Equal((AttendanceStatus.Late_Or_Early, "TIME-1"), ((await Day(e, 5)).Status, (await Day(e, 5)).RuleVersion));
        Assert.Equal((AttendanceStatus.Present, "TIME-2"), ((await Day(e, 6)).Status, (await Day(e, 6)).RuleVersion)); // ân hạn 30 phút
        var detail = (await _app.Send(new GetAttendanceQuery((await Day(e, 5)).Id))).Value;
        Assert.Equal((20, 2), (detail.LateMinutes, detail.Punches.Count));
    }

    /// <summary>
    /// Chi tiết công ngày cho thấy rõ nguồn số liệu (yêu cầu 2026-12-10, chỉ hiển thị – không đổi cách tính FR-TIME-003): ca và khoảng nhận lượt, từng lượt gốc
    /// kèm nguồn (máy chấm công theo tên, app, nhập tệp) và có được tính hay không, lượt app chờ duyệt chưa tính; danh sách ghi nguồn số liệu của ngày công.
    /// </summary>
    [Fact]
    public async Task Attendance_detail_shows_each_punch_source_and_what_was_counted()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(5), D(5)));
        await _app.Send(new AssignShiftsCommand([e], await Shift("DEM", 22, 6, overnight: true, breakMinutes: 30), D(4), D(4)));
        var period = await Period();
        await _app.Time(async db =>
        {
            db.TimeClockDevices.Add(TimeClockDevice.Create(_app.User.CompanyId, "SN123", "Máy cổng chính", null, 420, "10.0.0.5"));
            db.MobilePunches.Add(MobilePunch.Record(_app.User.CompanyId, e, "app-1", T(5, 12), null,
                new PunchLocation(21m, 105m, 30, false), new GeofenceMatch(null, 900, false, "Outside_Geofence"), null));
            await db.SaveChangesAsync();
            return 0;
        });
        await _app.Send(new ImportAttendanceRawCommand("ZK:SN123", [new RawPunchRequest("NV01", "z1", T(5, 7, 55), null)]));
        await _app.Send(new ImportAttendanceRawCommand("Mobile", [new RawPunchRequest("NV01", "m1", T(5, 17, 2), null)]));
        // 06:10 nằm trong khoảng nhận lượt của cả ca đêm 04/11 lẫn ca HC 05/11 nhưng gần cuối ca đêm hơn → ghép vào ca đêm, không tính cho ngày 05.
        await _app.Send(new ImportAttendanceRawCommand("TEP-HR", [new RawPunchRequest("NV01", "f1", T(5, 6, 10), null)]));

        await Calculate(period.Id);
        var day = await Day(e, 5);
        var detail = (await _app.Send(new GetAttendanceQuery(day.Id))).Value;

        Assert.Equal(AttendanceOrigin.Calculated, detail.Origin);
        Assert.Equal(("HC", T(5, 8), T(5, 17)), (detail.Shift!.Code, detail.Shift.Start, detail.Shift.End));
        Assert.Equal(T(5, 4), detail.Shift.AcceptFrom); // mặc định nhận lượt 240 phút trước / sau ca
        Assert.Collection(detail.PunchDetails,
            p => Assert.Equal((PunchSourceKind.Import, "TEP-HR", false), (p.Kind, p.Source, p.Counted)),
            p => Assert.Equal((PunchSourceKind.TimeClock, "Máy cổng chính", true), (p.Kind, p.SourceName, p.Counted)),
            p => Assert.Equal((PunchSourceKind.Mobile, (string?)null, true), (p.Kind, p.SourceName, p.Counted)));
        var pending = Assert.Single(detail.UncountedMobilePunches);
        Assert.Equal(("Pending_Review", "Outside_Geofence"), (pending.Status, pending.ReviewReason));

        var list = (await _app.Send(new ListAttendancesQuery(new PageRequest(), null, e, D(5), D(5), null))).Value;
        var item = Assert.Single(list.Items);
        Assert.Equal(AttendanceOrigin.Calculated, item.Origin);
        // Danh sách hiện luôn ca, giờ vào/ra kèm loại nguồn (lượt được tính sớm nhất/muộn nhất) – yêu cầu 2026-12-11.
        Assert.Equal(("HC", T(5, 7, 55), PunchSourceKind.TimeClock, T(5, 17, 2), PunchSourceKind.Mobile, 0, 0),
            (item.ShiftCode, item.ClockIn!.At, item.ClockIn.Kind, item.ClockOut!.At, item.ClockOut.Kind, item.LateMinutes, item.EarlyMinutes));
    }

    /// <summary>Bảng công lưới (2026-12-11, chỉ hiển thị): dòng theo mã nhân viên, ô theo ngày, cộng giờ công và đếm trạng thái; tìm theo mã; kỳ không tồn tại → 404.</summary>
    [Fact]
    public async Task Attendance_grid_has_one_row_per_employee_with_day_cells_and_totals()
    {
        var b = await Employee("NV02");
        var a = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([a, b], await Shift(), D(5), D(6)));
        var period = await Period();
        await Punch("NV01", ("1", T(5, 8)), ("2", T(5, 17)), ("3", T(6, 8, 40)), ("4", T(6, 17)));
        await Punch("NV02", ("5", T(5, 8)));
        await Calculate(period.Id);

        var grid = (await _app.Send(new GetAttendanceGridQuery(period.Id, null, null, null))).Value;
        Assert.Equal((D(1), D(30), 2), (grid.StartDate, grid.EndDate, grid.TotalCount));
        Assert.Equal(["NV01", "NV02"], grid.Rows.Select(r => r.EmployeeCode));
        var first = grid.Rows[0];
        Assert.Equal([D(5), D(6)], first.Days.Select(d => d.WorkDate));
        Assert.Equal(480 + 440, first.WorkedMinutes);
        Assert.Equal(1, first.StatusCounts["Present"]);
        Assert.Equal(1, first.StatusCounts["Late_Or_Early"]);
        Assert.Equal((T(6, 8, 40), 40), (first.Days[1].ClockIn!.At, first.Days[1].LateMinutes));
        Assert.Equal(2, grid.Rows[1].StatusCounts["Absent"] + grid.Rows[1].StatusCounts["Incomplete"]);

        var searched = (await _app.Send(new GetAttendanceGridQuery(period.Id, "NV02", null, null))).Value;
        Assert.Equal("NV02", Assert.Single(searched.Rows).EmployeeCode);
        var paged = (await _app.Send(new GetAttendanceGridQuery(period.Id, null, 2, 1))).Value;
        Assert.Equal(("NV02", 2), (Assert.Single(paged.Rows).EmployeeCode, paged.TotalCount));
        Assert.Equal(Ems.SharedKernel.Results.ErrorType.NotFound, (await _app.Send(new GetAttendanceGridQuery(Guid.NewGuid(), null, null, null))).Error.Type);

        // Tệp lưới: mỗi dòng một nhân viên, cột ngày ghi ký hiệu, cuối dòng tổng giờ và số ngày; lấy hết không phân trang và ghi nhật ký xuất.
        var all = (await _app.Send(new GetAttendanceGridQuery(period.Id, null, null, 1, Export: true))).Value;
        Assert.Equal(2, all.Rows.Count);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(l => l.ResourceType == "Attendance_Grid" && l.Action == "Export")));
        var table = AttendanceGridDocument.Build(all).Sections.Single().Table;
        // 2026-12-11: thêm 2 cột tổng trực (buổi, giờ) sau "Làm thêm".
        Assert.Equal(2 + 30 + 4 + 6, table.Columns.Count);
        Assert.Equal(("05", "Giờ công", "Trực (buổi)", "X"), (table.Columns[2 + 4], table.Columns[2 + 30], table.Columns[2 + 32], table.Columns[2 + 34]));
        var nv01 = table.Rows[0];
        Assert.Equal(("NV01", "X", "M", "", "15.33", "1", "1"), (nv01[0], nv01[2 + 4], nv01[2 + 5], nv01[2 + 6], nv01[2 + 30], nv01[2 + 34], nv01[2 + 35]));
        Assert.Contains("NV01", Encoding.UTF8.GetString(AttendanceGridDocument.Csv(all)));
    }

    [Fact]
    public async Task Attendance_grid_by_date_range_uses_latest_period_version_and_previews_uncalculated_days()
    {
        var a = await Employee("NV01");
        var b = await Employee("NV02");
        var hc = await Shift();
        await _app.Send(new AssignShiftsCommand([a, b], hc, D(29), new DateOnly(2026, 12, 2)));
        var period = await Period();
        await Punch("NV01", ("1", T(29, 8)), ("2", T(29, 17)), ("3", T(30, 8)), ("4", T(30, 17)),
            ("5", new DateTimeOffset(2026, 12, 1, 8, 45, 0, TimeSpan.FromHours(7))), ("6", new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.FromHours(7))));
        await Calculate(period.Id);
        // Khóa rồi mở khóa: v1 Superseded, v2 là bản sao – mỗi ngày chỉ hiện một dòng của bản mới nhất.
        var current = (await _app.Send(new ListAttendancePeriodsQuery("2026-11"))).Value.Single();
        var locked = (await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(current.RowVersion)))).Value;
        var v2 = (await _app.Send(new UnlockAttendancePeriodCommand(period.Id, V(locked.RowVersion), "Sai sót"))).Value;

        var grid = (await _app.Send(new GetAttendanceGridQuery(null, null, null, null, From: D(29), To: new DateOnly(2026, 12, 2)))).Value;
        Assert.Equal((null, null, D(29), new DateOnly(2026, 12, 2), 2), (grid.PeriodId, grid.PeriodCode, grid.StartDate, grid.EndDate, grid.TotalCount));
        var nv01 = grid.Rows.Single(r => r.EmployeeCode == "NV01");
        Assert.Equal([D(29), D(30), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2)], nv01.Days.Select(d => d.WorkDate));
        Assert.All(nv01.Days.Take(2), d => Assert.Equal((false, v2.Id), (d.Provisional, d.PeriodId)));
        var dec1 = nv01.Days[2];
        Assert.Equal((true, Guid.Empty, "Late_Or_Early", 45, 435), (dec1.Provisional, dec1.Id, dec1.Status, dec1.LateMinutes, dec1.WorkedMinutes));
        Assert.Equal(("HC", "Absent"), (nv01.Days[3].ShiftCode, nv01.Days[3].Status));
        Assert.Equal(480 + 480 + 435, nv01.WorkedMinutes);
        Assert.Equal(0, await _app.Time(db => db.Attendances.CountAsync(x => x.WorkDate > D(30)))); // tạm tính không lưu

        var picked = (await _app.Send(new GetAttendanceGridQuery(null, null, null, null, From: D(29), To: D(30), EmployeeIds: [b]))).Value;
        Assert.Equal("NV02", Assert.Single(picked.Rows).EmployeeCode);
        var file = AttendanceGridDocument.Build((await _app.Send(new GetAttendanceGridQuery(null, null, null, null, Export: true, From: D(29),
            To: new DateOnly(2026, 12, 2), EmployeeIds: [a]))).Value);
        Assert.Equal("M*", file.Sections.Single().Table.Rows[0][2 + 2]);
        Assert.Contains(file.Notes, n => n.Contains("tạm tính"));

        foreach (var bad in new[] { (D(5), (DateOnly?)null), (D(5), D(4)), (D(1), D(1).AddDays(62)) })
            Assert.Equal("TIME_GRID_RANGE_INVALID", (await _app.Send(new GetAttendanceGridQuery(null, null, null, null, From: bad.Item1, To: bad.Item2))).Error.Code);
        Assert.True((await _app.Send(new GetAttendanceGridQuery(null, null, null, null, From: D(1), To: D(1).AddDays(61)))).IsSuccess);

        // Danh sách: lọc nhiều nhân viên.
        var list = (await _app.Send(new ListAttendancesQuery(new PageRequest(1, 50), null, null, null, null, null, EmployeeIds: [b]))).Value;
        Assert.All(list.Items, i => Assert.Equal(b, i.EmployeeId));
        Assert.NotEmpty(list.Items);
    }

    [Fact]
    public async Task Attendance_grid_filters_by_primary_department()
    {
        var unit = (await _app.Send(new Ems.Modules.Organization.Application.Departments.CreateDepartmentCommand("KN", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new Ems.Modules.Organization.Application.Positions.CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        var inside = await Employee("NV01");
        await _app.Send(new CreateAssignmentCommand(inside, position, unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", inside);
        var outside = await Employee("NV02");
        await _app.Send(new AssignShiftsCommand([inside, outside], await Shift(), D(5), D(5)));
        var period = await Period();
        await Calculate(period.Id);

        var all = (await _app.Send(new GetAttendanceGridQuery(period.Id, null, null, null))).Value;
        Assert.Equal(2, all.TotalCount);
        var filtered = (await _app.Send(new GetAttendanceGridQuery(period.Id, null, null, null, unit))).Value;
        Assert.Equal("NV01", Assert.Single(filtered.Rows).EmployeeCode);
        Assert.Empty((await _app.Send(new GetAttendanceGridQuery(period.Id, null, null, null, Guid.NewGuid()))).Value.Rows);
    }

    [Fact]
    public async Task Attendance_list_places_a_single_punch_by_the_nearer_shift_boundary_and_shows_lateness()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(5), D(6)));
        var period = await Period();
        await Punch("NV01", ("1", T(5, 16, 50)), ("2", T(6, 8, 25)), ("3", T(6, 16, 40)));
        await Calculate(period.Id);

        var items = (await _app.Send(new ListAttendancesQuery(new PageRequest(), null, e, D(5), D(6), null))).Value.Items.OrderBy(i => i.WorkDate).ToList();
        Assert.Equal((AttendanceStatus.Incomplete.ToString(), (DateTimeOffset?)null, T(5, 16, 50)), (items[0].Status, items[0].ClockIn?.At, items[0].ClockOut!.At));
        Assert.Equal((T(6, 8, 25), T(6, 16, 40), 25, 20), (items[1].ClockIn!.At, items[1].ClockOut!.At, items[1].LateMinutes, items[1].EarlyMinutes));
        Assert.Equal(PunchSourceKind.Import, items[1].ClockIn!.Kind); // "MAY-01" = nhập tệp / tích hợp
    }

    // ---- Hồi quy sau rà soát 2026-11-12 ----

    [Fact]
    public async Task FR_TIME_006_shift_with_calculated_attendance_cannot_be_cancelled()
    {
        var e = await Employee("NV01");
        var assigned = (await _app.Send(new AssignShiftsCommand([e], await Shift(), D(10), D(11)))).Value;
        var period = await Period();
        await Calculate(period.Id);
        var calculated = assigned.Single(a => a.WorkDate == D(10));
        Assert.Equal("TIME_ATTENDANCE_ALREADY_CALCULATED",
            (await _app.Send(new CancelShiftAssignmentCommand(calculated.Id, V(calculated.RowVersion)))).Error.Code); // công đã tính: đổi qua giải trình
        Assert.Equal(calculated.Id, (await Day(e, 10)).ShiftAssignmentId); // dòng công vẫn trỏ ca còn hiệu lực

        // Ca chưa tính công thì hủy được.
        var later = (await _app.Send(new AssignShiftsCommand([e], await Shift("CA2"), D(25), D(25)))).Value.Single();
        Assert.True((await _app.Send(new CancelShiftAssignmentCommand(later.Id, V(later.RowVersion)))).IsSuccess);
    }

    [Fact]
    public async Task FR_TIME_004_quota_is_rechecked_when_the_approval_is_applied()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(16), D(20)));
        var first = (await _app.Send(new CreateLeaveRequestCommand(e, "Annual", T(16, 0), T(18, 0), null))).Value; // 2 ngày
        var second = (await _app.Send(new CreateLeaveRequestCommand(e, "Annual", T(19, 0), T(21, 0), null))).Value; // 2 ngày
        // Cả hai được trình khi quỹ còn 2 ngày (ảnh chụp lúc trình), đơn đầu được duyệt trước.
        var secondVersion = await _app.WithScope(async sp => (await sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>()
            .Single(p => p.ResourceType == "Leave_Request").GetSnapshotAsync(second.Id)).Value.Version);
        await _app.ApproveAsync("Leave_Request", first.Id);
        await _app.WithScope(async sp =>
        {
            await sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Leave_Request")
                .ApplyAsync(new Ems.BuildingBlocks.Application.Workflow.WorkflowCompletion(Guid.NewGuid(), "Leave_Request", second.Id, secondVersion,
                    Ems.BuildingBlocks.Application.Workflow.WorkflowOutcome.Approved));
            return 0;
        });
        var statuses = await _app.Time(db => db.LeaveRequests.Where(l => l.EmployeeId == e).OrderBy(l => l.StartAt).Select(l => l.Status.ToString()).ToListAsync());
        Assert.Equal(["Approved", "Draft"], statuses); // không vượt quỹ 2 ngày
    }

    [Fact]
    public async Task FR_TIME_005_006_overtime_only_after_approved_adjustment_and_raw_is_untouched()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(10), D(10)));
        var period = await Period();
        await Punch("NV01", ("1", T(10, 8)), ("2", T(10, 20)));
        await Calculate(period.Id);
        var day = await Day(e, 10);
        Assert.Equal(0, day.ApprovedOvertimeMinutes); // có mặt ngoài ca chưa là làm thêm

        var adjustment = (await _app.Send(new CreateAttendanceAdjustmentCommand(day.Id, "Trực thêm theo phân công", new AdjustmentValue(null, 180, null)))).Value;
        Assert.Equal(0, (await Day(e, 10)).ApprovedOvertimeMinutes); // chưa duyệt chưa cập nhật

        await _app.ApproveAsync("Attendance_Adjustment", adjustment.Id);

        Assert.Equal(180, (await Day(e, 10)).ApprovedOvertimeMinutes);
        await Calculate(period.Id);
        Assert.Equal(180, (await Day(e, 10)).ApprovedOvertimeMinutes); // tính lại vẫn giữ giải trình đã duyệt
        Assert.Equal(2, await _app.Time(db => db.AttendanceRaws.CountAsync()));
    }

    [Fact]
    public async Task API_TIME_02_05_manual_attendance_is_confirmed_through_workflow_and_calculated_cannot_be_patched()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(11), D(11)));
        var period = await Period();
        var manual = (await _app.Send(new CreateManualAttendanceCommand(e, D(12), 480))).Value;
        Assert.Equal(("Draft", "MANUAL"), (manual.Status, manual.RuleVersion));

        var updated = (await _app.Send(new UpdateManualAttendanceCommand(manual.Id, V(manual.RowVersion), 420))).Value;
        await _app.ApproveAsync("Attendance", manual.Id);
        Assert.Equal((AttendanceStatus.Present, 420), ((await Day(e, 12)).Status, (await Day(e, 12)).WorkedMinutes));
        Assert.Equal("TIME_ATTENDANCE_NOT_DRAFT", (await _app.Send(new UpdateManualAttendanceCommand(manual.Id, V(updated.RowVersion), 300))).Error.Code);

        await Calculate(period.Id);
        var calculated = await Day(e, 11);
        Assert.Equal("TIME_ATTENDANCE_NOT_MANUAL",
            (await _app.Send(new UpdateManualAttendanceCommand(calculated.Id, calculated.RowVersion, 480))).Error.Code);
        Assert.Equal(420, (await Day(e, 12)).WorkedMinutes); // tính lại không ghi đè công nhập tay
    }

    // ---- Nghỉ phép ----

    [Fact]
    public async Task FR_TIME_004_overlap_quota_approval_and_cancellation_refund()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(16), D(20)));
        var period = await Period();
        await Calculate(period.Id);

        var leave = (await _app.Send(new CreateLeaveRequestCommand(e, "annual", T(16, 0), T(17, 0), "Việc gia đình"))).Value;
        Assert.Equal("Annual", leave.Type);
        Assert.Equal("TIME_LEAVE_OVERLAP", (await _app.Send(new CreateLeaveRequestCommand(e, "Unpaid", T(16, 12), T(16, 14), null))).Error.Code);
        Assert.Equal("TIME_LEAVE_TYPE_UNKNOWN", (await _app.Send(new CreateLeaveRequestCommand(e, "Khac", T(25, 8), T(25, 9), null))).Error.Code);

        await _app.ApproveAsync("Leave_Request", leave.Id);
        Assert.Equal(AttendanceStatus.Leave, (await Day(e, 16)).Status); // tính lại ngày bị ảnh hưởng ở kỳ đang mở
        var balance = (await _app.Send(new GetLeaveBalanceQuery(e, 2026))).Value.Single();
        Assert.Equal((2m, 1m, 1m), (balance.Entitlement, balance.Used, balance.Remaining));

        var tooMuch = (await _app.Send(new CreateLeaveRequestCommand(e, "Annual", T(18, 0), T(20, 0), null))).Value;
        var submit = await _app.WithScope(sp => sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>()
            .Single(p => p.ResourceType == "Leave_Request").GetSnapshotAsync(tooMuch.Id));
        Assert.Equal("TIME_LEAVE_QUOTA_EXCEEDED", submit.Error.Code);

        var draft = await _app.Send(new CancelLeaveRequestCommand(tooMuch.Id, V(tooMuch.RowVersion)));
        Assert.Equal(("Cancelled", (Ems.Modules.Platform.Contracts.WorkflowInstanceDto?)null), (draft.Value.Request.Status, draft.Value.Workflow));

        await _app.ApproveAsync("Leave_Request_Cancellation", leave.Id); // hủy đơn đã duyệt: duyệt xong mới hoàn quỹ
        Assert.Equal(0m, (await _app.Send(new GetLeaveBalanceQuery(e, 2026))).Value.Single().Used);
        Assert.Equal(AttendanceStatus.Absent, (await Day(e, 16)).Status);
    }

    // ---- Kỳ công ----

    [Fact]
    public async Task FR_TIME_007_close_requires_no_pending_items_and_unlock_creates_new_version()
    {
        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(10), D(10)));
        var period = await Period();
        await Punch("NV01", ("1", T(10, 8)), ("2", T(10, 17)));
        await Calculate(period.Id);
        var adjustment = (await _app.Send(new CreateAttendanceAdjustmentCommand((await Day(e, 10)).Id, "Bổ sung", new AdjustmentValue(null, 30, null)))).Value;

        var blocked = await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(period.RowVersion)));
        Assert.Equal("TIME_PERIOD_NOT_READY", blocked.Error.Code);
        Assert.True(blocked.Error.FieldErrors!.ContainsKey("adjustments"));

        await _app.ApproveAsync("Attendance_Adjustment", adjustment.Id);
        var current = (await _app.Send(new ListAttendancePeriodsQuery("2026-11"))).Value.Single();
        var locked = (await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(current.RowVersion)))).Value;
        Assert.Equal("Locked", locked.Status);
        Assert.Equal("TIME_PERIOD_NOT_OPEN", (await _app.Send(new CalculateAttendancePeriodCommand(period.Id, null))).Error.Code);

        var api = () => _app.WithScope(sp => sp.GetRequiredService<IAttendanceModuleApi>().GetLockedPeriodAsync("2026-11"));
        var v1 = await api();
        Assert.Equal((1, 30), (v1!.VersionNumber, v1.Rows.Single().ApprovedOvertimeMinutes));

        var v2 = (await _app.Send(new UnlockAttendancePeriodCommand(period.Id, V(locked.RowVersion), "Sai sót sau khóa"))).Value;
        Assert.Equal((2, "Open"), (v2.VersionNumber, v2.Status));
        Assert.Null(await api()); // PAY chờ phiên bản khóa mới
        Assert.Equal("Superseded", (await _app.Send(new ListAttendancePeriodsQuery("2026-11"))).Value.Single(p => p.VersionNumber == 1).Status);
        Assert.Equal(2, await _app.Time(db => db.Attendances.CountAsync())); // bản cũ giữ nguyên, bản mới là bản sao

        await Calculate(v2.Id);
        var copied = await _app.Time(db => db.Attendances.SingleAsync(a => a.PeriodId == v2.Id));
        Assert.Equal(30, copied.ApprovedOvertimeMinutes); // giải trình đã duyệt ở phiên bản trước vẫn áp
        await _app.Send(new CloseAttendancePeriodCommand(v2.Id, V(v2.RowVersion)));
        Assert.Equal(2, (await api())!.VersionNumber);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Unlock" && a.BeforeAfter!.Contains("Sai sót"))));
    }

    // ---- Phạm vi, báo cáo, xuất ----

    [Fact]
    public async Task Scope_report_and_export_follow_employee_permissions()
    {
        var mine = await Employee("NV01");
        var other = await Employee("NV02");
        await _app.Send(new AssignShiftsCommand([mine, other], await Shift(), D(10), D(10)));
        var period = await Period();
        await Punch("NV01", ("1", T(10, 8, 45)), ("2", T(10, 17))); // muộn 45 phút > ân hạn 30 phút của TIME-2
        await Calculate(period.Id);

        _app.Permissions.Scopes[TimePermissions.AttendanceRead] = [new PermissionScope(ScopeTypes.AssignedRecord, mine)];
        var list = (await _app.Send(new ListAttendancesQuery(new PageRequest(), period.Id, null, null, null, null))).Value;
        Assert.Equal(mine, Assert.Single(list.Items).EmployeeId);

        var report = (await _app.Send(new GetAttendanceReportQuery(period.Id, false))).Value;
        var row = Assert.Single(report.Employees);
        Assert.Equal(("NV01", 1, 45), (row.EmployeeCode, row.LateOrEarly, row.LateMinutes));
        Assert.Contains("NV01", Encoding.UTF8.GetString(AttendanceReportCsv.Write(report)));

        var export = await _app.Send(new ExportDataQuery("Attendance", new Dictionary<string, string?> { ["Attendance_Period_ID"] = period.Id.ToString() }));
        Assert.Equal(1, export.Value.Rows);
        Assert.Equal("EXPORT_FILTER_INVALID", (await _app.Send(new ExportDataQuery("Attendance", new Dictionary<string, string?>()))).Error.Code);
    }

    [Fact]
    public async Task BR_TIME_01_used_shift_times_cannot_change()
    {
        var e = await Employee("NV01");
        var shift = (await _app.Send(new CreateWorkShiftCommand("HC", "Hành chính", new TimeOnly(8, 0), new TimeOnly(17, 0), false, 60))).Value;
        await _app.Send(new AssignShiftsCommand([e], shift.Id, D(10), D(10)));

        Assert.Equal("TIME_SHIFT_IN_USE", (await _app.Send(new UpdateWorkShiftCommand(shift.Id, V(shift.RowVersion), "HC", "HC", new TimeOnly(7, 30),
            new TimeOnly(17, 0), false, 60))).Error.Code);
        Assert.True((await _app.Send(new UpdateWorkShiftCommand(shift.Id, V(shift.RowVersion), "HC", "Hành chính mới", new TimeOnly(8, 0),
            new TimeOnly(17, 0), false, 60))).IsSuccess);
        Assert.Equal("TIME_SHIFT_ASSIGNMENT_EXISTS", (await _app.Send(new AssignShiftsCommand([e], shift.Id, D(10), D(11)))).Error.Code);
    }

    /// <summary>ui-gaps (2026-11-22): đơn đã trình giữ trạng thái Nháp (sổ 06) – danh sách báo "đang chờ duyệt" và lọc được theo đó.</summary>
    [Fact]
    public async Task Leave_list_flags_and_filters_requests_waiting_for_approval()
    {
        var approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-nghi", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand("QT-NGHI", "Duyệt đơn nghỉ",
            "Leave_Request"))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{approver}}"] } } ] }""";
        var version = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
            _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(version.Id, V(version.RowVersion)));

        var e = await Employee("NV01");
        await _app.Send(new AssignShiftsCommand([e], await Shift(), D(16), D(20)));
        var submitted = (await _app.Send(new CreateLeaveRequestCommand(e, "Unpaid", T(16, 0), T(17, 0), null))).Value;
        var draft = (await _app.Send(new CreateLeaveRequestCommand(e, "Unpaid", T(19, 0), T(20, 0), null))).Value;
        var instance = (await _app.Send(new SubmitLeaveRequestCommand(submitted.Id))).Value;

        async Task<IReadOnlyList<LeaveRequestListItemDto>> List(bool? pending) =>
            (await _app.Send(new ListLeaveRequestsQuery(new PageRequest(), e, null, pending))).Value.Items;
        var all = await List(null);
        Assert.Equal(("Draft", true), (all.Single(l => l.Id == submitted.Id).Status, all.Single(l => l.Id == submitted.Id).PendingApproval));
        Assert.False(all.Single(l => l.Id == draft.Id).PendingApproval);
        Assert.Equal([submitted.Id], (await List(true)).Select(l => l.Id));
        Assert.Equal([draft.Id], (await List(false)).Select(l => l.Id)); // bỏ đơn đang chờ duyệt (lọc "Nháp" = chưa trình)

        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instance.Id));
        var me = _app.User.UserId;
        _app.User.UserId = approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id,
            Ems.Modules.Platform.Domain.WorkflowTaskDecision.Approved, null))).IsSuccess);
        _app.User.UserId = me;
        await _app.RunWorkflowOutboxAsync();

        var approved = (await List(null)).Single(l => l.Id == submitted.Id);
        Assert.Equal(("Approved", false), (approved.Status, approved.PendingApproval));
        Assert.Empty(await List(true));
    }

    public void Dispose() => _app.Dispose();
}
