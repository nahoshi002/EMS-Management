using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.TimeAttendance.Application.Rosters;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>
/// Phân ca bệnh viện (chốt 2026-11-14): ràng buộc cơ bản (nghỉ tối thiểu, nghỉ bù sau trực, nghỉ phép, một ca/ngày), xếp tự động theo định biên chia đều
/// ca đêm, mẫu xoay ca, bảng phân ca Nháp → SYS → Công bố thành phân ca, đổi ca có đồng nghiệp đồng ý + duyệt.
/// </summary>
public sealed class RosterTests : IDisposable
{
    private readonly TestApp _app = new();

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private static DateOnly D(int day) => new(2026, 11, day);

    private static PlannedShift Shift(string code, int start, int end, bool overnight, bool night = false, int restAfter = 0, bool duty = false)
    {
        var shift = WorkShift.Create(Guid.NewGuid(), code, code, new TimeOnly(start, 0), new TimeOnly(end, 0), overnight, 0);
        return new PlannedShift(Guid.NewGuid(), code, shift, night, restAfter, duty);
    }

    [Fact]
    public void Planner_reports_short_rest_post_duty_rest_leave_and_double_booking()
    {
        var morning = Shift("S", 7, 13, false);
        var night = Shift("D", 19, 7, true, night: true);
        var duty = Shift("TR", 7, 7, true, night: true, restAfter: 1440, duty: true); // trực 24 giờ, nghỉ bù 24 giờ
        var shifts = new[] { morning, night, duty }.ToDictionary(s => s.Id);
        var a = Guid.NewGuid();
        var leave = new Dictionary<Guid, IReadOnlySet<DateOnly>> { [a] = new HashSet<DateOnly> { D(20) } };
        var planner = new RosterPlanner(shifts, 660, new HashSet<DateOnly>(), leave);

        var violations = planner.Check(
        [
            new PlanCell(a, D(16), night.Id, false), new PlanCell(a, D(17), morning.Id, false), // đêm 19–07 rồi sáng 07–13: nghỉ 0 giờ
            new PlanCell(a, D(18), duty.Id, false), new PlanCell(a, D(19), morning.Id, false),  // trực 24 giờ hết 07:00 ngày 19 – sáng ngày 19 thiếu nghỉ bù
            new PlanCell(a, D(20), morning.Id, false),                                          // ngày nghỉ phép
            new PlanCell(a, D(22), morning.Id, false), new PlanCell(a, D(22), night.Id, false), // hai ca một ngày
        ]);
        Assert.Contains(violations, v => v.Date == D(17) && v.Kind == "Rest");
        Assert.Contains(violations, v => v.Date == D(19) && v.Kind == "Rest" && v.Message.Contains("24g00"));
        Assert.Contains(violations, v => v.Date == D(20) && v.Kind == "Leave");
        Assert.Contains(violations, v => v.Date == D(22) && v.Kind == "DoubleBooked");
        // Trực xong nghỉ đủ 24 giờ (sáng ngày 20 – nhưng ngày 20 nghỉ phép nên chỉ báo Leave, không báo Rest).
        Assert.DoesNotContain(violations, v => v.Date == D(20) && v.Kind == "Rest");
        // Hai ô cố định (phân ca ngoài bảng) với nhau không thuộc trách nhiệm của bảng.
        Assert.Empty(planner.Check([new PlanCell(a, D(16), night.Id, true), new PlanCell(a, D(17), morning.Id, true)]));
    }

    [Fact]
    public void Generator_meets_minimum_staffing_spreads_nights_and_respects_rest()
    {
        var morning = Shift("S", 7, 13, false);
        var night = Shift("D", 19, 7, true, night: true);
        var shifts = new[] { morning, night }.ToDictionary(s => s.Id);
        var department = Guid.NewGuid();
        var employees = Enumerable.Range(1, 4).Select(i => new PlanEmployee(Guid.NewGuid(), $"DD0{i}", $"Điều dưỡng {i}", null)).ToList();
        var leave = new Dictionary<Guid, IReadOnlySet<DateOnly>> { [employees[0].EmployeeId] = new HashSet<DateOnly> { D(17) } };
        var planner = new RosterPlanner(shifts, 660, new HashSet<DateOnly>(), leave);
        var requirements = new[]
        {
            StaffingRequirement.Create(Guid.NewGuid(), department, night.Id, null, 1, "1234567"),
            StaffingRequirement.Create(Guid.NewGuid(), department, morning.Id, null, 2, "12345"),
        };

        var cells = planner.Generate(requirements, [], employees, D(16), D(23)); // thứ Hai 16 – thứ Hai 23
        Assert.Empty(planner.Shortages(requirements, cells, employees.ToDictionary(e => e.EmployeeId), D(16), D(23)));
        Assert.Empty(planner.Check(cells));
        Assert.DoesNotContain(cells, c => c.EmployeeId == employees[0].EmployeeId && c.Date == D(17)); // nghỉ phép
        var nights = planner.Loads(cells, employees.Select(e => e.EmployeeId)).Select(l => l.Nights).ToList();
        Assert.Equal(8, nights.Sum());
        Assert.True(nights.Max() - nights.Min() <= 1, string.Join(",", nights)); // chia đều ca đêm
        Assert.DoesNotContain(cells, c => c.Date == D(21) && c.ShiftId == morning.Id); // thứ Bảy không yêu cầu ca sáng

        // Không đủ người: báo thiếu, không xếp vi phạm.
        var few = employees.Take(1).ToList();
        var partial = planner.Generate(requirements, [], few, D(16), D(17));
        Assert.NotEmpty(planner.Shortages(requirements, partial, few.ToDictionary(e => e.EmployeeId), D(16), D(17)));
        Assert.Empty(planner.Check(partial));
    }

    [Fact]
    public void Rotation_pattern_cycles_with_offset()
    {
        var pattern = RotationPattern.Create(Guid.NewGuid(), "SCDN", "Sáng-Chiều-Đêm-Nghỉ", ["S", "C", "D", null]);
        Assert.Equal(["S", "C", "D", null, "S"], Enumerable.Range(0, 5).Select(i => pattern.ShiftOn(D(16).AddDays(i), D(16), 0)));
        Assert.Equal("C", pattern.ShiftOn(D(16), D(16), 1));
        Assert.Null(pattern.ShiftOn(D(15), D(16), 0)); // trước ngày bắt đầu chu kỳ: lùi vòng về ngày cuối (nghỉ)
        Assert.Equal("D", pattern.ShiftOn(D(14), D(16), 0));
        Assert.Equal(ErrorType.Validation, Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() =>
            RotationPattern.Create(Guid.NewGuid(), "X", "x", [null, null])).Error.Type);
    }

    [Fact]
    public async Task Roster_draft_is_checked_published_into_assignments_and_swaps_need_counterpart_and_approval()
    {
        var unit = (await _app.Send(new CreateDepartmentCommand("HSTC", "Khoa Hồi sức", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var nurse = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 10, null))).Value.Id;
        var staff = new List<Guid>();
        foreach (var code in new[] { "DD01", "DD02", "DD03" })
        {
            var e = (await _app.Send(new CreateEmployeeCommand(code, $"Điều dưỡng {code}", null, null, null, null, null))).Value.Id;
            await _app.Send(new CreateAssignmentCommand(e, nurse, unit, true, new DateOnly(2025, 1, 1), null));
            await _app.ApproveAsync("Employee", e);
            staff.Add(e);
        }
        var morning = (await _app.Send(new CreateWorkShiftCommand("S", "Sáng", new TimeOnly(7, 0), new TimeOnly(13, 0), false, 0))).Value;
        var night = (await _app.Send(new CreateWorkShiftCommand("D", "Đêm", new TimeOnly(19, 0), new TimeOnly(7, 0), true, 0))).Value;
        Assert.True((await _app.Send(new SaveShiftSettingCommand(night.Id, "Work", true, 0))).IsSuccess);
        Assert.True((await _app.Send(new CreateStaffingRequirementCommand(unit, night.Id, nurse, 1, "1234567"))).IsSuccess);

        var created = await _app.Send(new CreateRosterCommand(unit, D(16), D(22)));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        Assert.Equal(3, created.Value.Employees.Count);
        Assert.Equal(7, created.Value.Shortages.Count); // chưa xếp ca đêm nào
        Assert.Equal("TIME_ROSTER_EXISTS", (await _app.Send(new CreateRosterCommand(unit, D(20), D(25)))).Error.Code);

        var generated = (await _app.Send(new GenerateRosterCommand(created.Value.Roster.Id, V(created.Value.RowVersion)))).Value;
        Assert.Equal(7, generated.Entries.Count(e => e.Source == "Auto"));
        Assert.Empty(generated.Shortages);
        Assert.Empty(generated.Violations);

        // Xếp tay ca sáng ngay sau ca đêm → vi phạm nghỉ tối thiểu, chặn trình.
        var nightCell = generated.Entries.First(e => e.WorkDate == D(16));
        var broken = (await _app.Send(new SetRosterCellsCommand(generated.Roster.Id, V(generated.RowVersion),
            [new RosterCellRequest(nightCell.EmployeeId, D(17), morning.Id)]))).Value;
        Assert.Contains(broken.Violations, v => v.Kind is "Rest" or "DoubleBooked");
        Assert.Equal("TIME_ROSTER_CONSTRAINTS", (await _app.Send(new SubmitRosterCommand(broken.Roster.Id))).Error.Code);
        var fixedView = (await _app.Send(new SetRosterCellsCommand(broken.Roster.Id, V(broken.RowVersion),
            [new RosterCellRequest(nightCell.EmployeeId, D(17), null)]))).Value;
        Assert.Empty(fixedView.Violations);
        // Còn thiếu ca đêm ngày 17 nếu người trực đêm 17 vừa bị bỏ – kiểm định biên bình thường.
        Assert.All(fixedView.Shortages, s => Assert.Equal(night.Id, s.WorkShiftId));

        // Duyệt SYS (giả lập Worker) → công bố thành phân ca.
        await _app.Time(async db =>
        {
            var r = await db.Rosters.SingleAsync(x => x.Id == fixedView.Roster.Id);
            r.Submit();
            return await db.SaveChangesAsync();
        });
        await _app.ApproveAsync("Roster", fixedView.Roster.Id);
        var published = (await _app.Send(new GetRosterQuery(fixedView.Roster.Id))).Value;
        Assert.Equal("Published", published.Roster.Status);
        var assignments = await _app.Time(db => db.ShiftAssignments.Where(a => a.Status == ShiftAssignmentStatus.Planned).ToListAsync());
        Assert.Equal(fixedView.Entries.Count, assignments.Count);
        Assert.All(published.Entries, e => Assert.NotNull(e.ShiftAssignmentId));

        // Phiên bản mới: duyệt xong thay phân ca của bản trước.
        var next = (await _app.Send(new NewRosterVersionCommand(published.Roster.Id, "Bổ sung người trực ngày 17"))).Value;
        Assert.Equal((2, "Draft"), (next.Roster.VersionNumber, next.Roster.Status));
        Assert.Empty(next.Violations); // phân ca do bản trước ghi không tính là "ngoài bảng"

        // Đổi ca: DD có ca đêm ngày 18 nhờ đồng nghiệp làm thay.
        var target = assignments.First(a => a.WorkDate == D(18));
        var colleague = staff.First(s => s != target.EmployeeId && !assignments.Any(a => a.EmployeeId == s && a.WorkDate == D(18)));
        var requesterUser = (await _app.Send(new CreateUserCommand("yc01", "Employee", target.EmployeeId, null))).Value.Id;
        var colleagueUser = (await _app.Send(new CreateUserCommand("dn01", "Employee", colleague, null))).Value.Id;
        var admin = _app.User.UserId;
        _app.User.UserId = requesterUser;
        var swap = await _app.Send(new CreateShiftSwapCommand("Cover", target.Id, colleague, null, "Con ốm"));
        Assert.True(swap.IsSuccess, swap.IsFailure ? swap.Error.Code + " " + swap.Error.Message : null);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new RespondShiftSwapCommand(swap.Value.Request.Id, V(swap.Value.RowVersion), true))).Error.Type);
        _app.User.UserId = colleagueUser;
        Assert.Contains((await _app.Send(new ListMySwapsQuery())).Value, s => s.IAmCounterpart && s.Request.Id == swap.Value.Request.Id);
        // Chưa cấu hình quy trình duyệt: trình không được → vẫn chờ đồng nghiệp trả lời.
        Assert.True((await _app.Send(new RespondShiftSwapCommand(swap.Value.Request.Id, V(swap.Value.RowVersion), true))).IsFailure);
        _app.User.UserId = admin;
        var pending = await _app.Time(db => db.ShiftSwapRequests.SingleAsync());
        Assert.Equal(ShiftSwapRequestStatus.Pending_Counterpart, pending.Status);

        // Có quy trình (trưởng khoa duyệt) → đồng ý = trình; duyệt → đổi phân ca.
        var approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "truongkhoa", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand("QT-DOICA", "Duyệt đổi ca",
            "Shift_Swap_Request"))).Value;
        var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id,
            $$"""{ "steps": [ { "code": "TK", "order": 1, "approver": { "type": "Users", "userIds": ["{{approver}}"] } } ] }""", _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        _app.User.UserId = colleagueUser;
        var accepted = await _app.Send(new RespondShiftSwapCommand(pending.Id, pending.RowVersion, true));
        Assert.True(accepted.IsSuccess, accepted.IsFailure ? accepted.Error.Code + " " + accepted.Error.Message : null);
        Assert.Equal("Pending_Approval", accepted.Value.Request.Status);
        _app.User.UserId = admin;
        await _app.ApproveAsync("Shift_Swap_Request", pending.Id);
        Assert.Equal(ShiftSwapRequestStatus.Approved, (await _app.Time(db => db.ShiftSwapRequests.SingleAsync())).Status);
        var after = await _app.Time(db => db.ShiftAssignments.Where(a => a.WorkDate == D(18) && a.Status == ShiftAssignmentStatus.Planned).ToListAsync());
        Assert.Equal(colleague, Assert.Single(after).EmployeeId);
    }

    public void Dispose() => _app.Dispose();
}
