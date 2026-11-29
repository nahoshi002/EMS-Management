using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// Hàm lấy theo lô (tối ưu 2026-11-29) phải cho đúng kết quả như hàm lấy từng cái: tài khoản theo nhân viên, phân công chính theo ngày,
/// người của nhiều đơn vị, tồn tại nhân viên.
/// </summary>
public sealed class BatchLookupTests : IDisposable
{
    private readonly TestApp _app = new();

    private async Task<Guid> Employee(string code, bool withUser = true, bool locked = false)
    {
        var employee = (await _app.Send(new CreateEmployeeCommand(code, code, null, null, null, null, null))).Value.Id;
        if (withUser)
            await _app.Sec(async db =>
            {
                var user = User.Create(_app.User.CompanyId, code.ToLowerInvariant(), UserType.Employee, employee, null);
                if (locked) user.Lock("thử", _app.Clock.Now);
                db.Users.Add(user);
                return await db.SaveChangesAsync();
            });
        return employee;
    }

    private async Task<Guid> Unit(string code)
    {
        var department = (await _app.Send(new CreateDepartmentCommand(code, code, null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", department);
        return department;
    }

    private Task<T> With<T>(Func<IHumanResourceModuleApi, ISecurityModuleApi, Task<T>> action) =>
        _app.WithScope(sp => action(sp.GetRequiredService<IHumanResourceModuleApi>(), sp.GetRequiredService<ISecurityModuleApi>()));

    [Fact]
    public async Task Active_users_by_employees_match_single_lookup()
    {
        var a = await Employee("A01");
        var b = await Employee("B01", withUser: false);
        var c = await Employee("C01", locked: true);
        var map = await With((_, sec) => sec.GetActiveUserIdsByEmployeesAsync([a, b, c, a]));
        Assert.Equal([a], map.Keys);
        Assert.Equal(await With((_, sec) => sec.FindActiveUserIdByEmployeeAsync(a)), map[a]);
        Assert.Empty(await With((_, sec) => sec.GetActiveUserIdsByEmployeesAsync([])));
    }

    [Fact]
    public async Task Primary_placements_and_timeline_follow_effective_dates()
    {
        var unit1 = await Unit("K1");
        var unit2 = await Unit("K2");
        var p1 = (await _app.Send(new CreatePositionCommand(unit1, "P1", "P1", 5, null))).Value.Id;
        var p2 = (await _app.Send(new CreatePositionCommand(unit2, "P2", "P2", 5, null))).Value.Id;
        var e = await Employee("E01");
        var none = await Employee("N01");
        await _app.Send(new CreateAssignmentCommand(e, p1, unit1, true, new DateOnly(2025, 1, 1), new DateOnly(2025, 7, 1)));
        await _app.Send(new CreateAssignmentCommand(e, p2, unit2, true, new DateOnly(2025, 7, 1), null));

        var march = await With((hr, _) => hr.GetPrimaryPlacementsAsync([e, none], new DateOnly(2025, 3, 1)));
        Assert.Equal(unit1, Assert.Single(march).Value.DepartmentId);
        Assert.Equal((await With((hr, _) => hr.GetPrimaryPlacementAsync(e, new DateOnly(2025, 9, 1))))!.DepartmentId,
            (await With((hr, _) => hr.GetPrimaryPlacementsAsync([e], new DateOnly(2025, 9, 1))))[e].DepartmentId);

        var timeline = await With((hr, _) => hr.GetPrimaryPlacementTimelineAsync([e, none], new DateOnly(2025, 6, 1), new DateOnly(2025, 8, 1)));
        Assert.Equal(unit1, timeline.At(e, new DateOnly(2025, 6, 30))?.DepartmentId);
        Assert.Equal(unit2, timeline.At(e, new DateOnly(2025, 7, 1))?.DepartmentId); // [từ, đến): ngày đến thuộc phân công sau
        Assert.Null(timeline.At(none, new DateOnly(2025, 7, 1)));
    }

    [Fact]
    public async Task Department_users_and_existing_employees_in_one_call()
    {
        var unit1 = await Unit("K1");
        var unit2 = await Unit("K2");
        var p1 = (await _app.Send(new CreatePositionCommand(unit1, "P1", "P1", 5, null))).Value.Id;
        var p2 = (await _app.Send(new CreatePositionCommand(unit2, "P2", "P2", 5, null))).Value.Id;
        var a = await Employee("A01");
        var b = await Employee("B01");
        var noUser = await Employee("C01", withUser: false);
        foreach (var (emp, pos, unit) in new[] { (a, p1, unit1), (b, p2, unit2), (noUser, p1, unit1) })
        {
            await _app.Send(new CreateAssignmentCommand(emp, pos, unit, true, new DateOnly(2025, 1, 1), null));
            await _app.ApproveAsync("Employee", emp);
        }
        var today = _app.Clock.Now.Date;
        var on = DateOnly.FromDateTime(today);
        var users = await With((hr, _) => hr.GetDepartmentUserIdsAsync([unit1, unit2], on));
        var expected = (await With((_, sec) => sec.GetActiveUserIdsByEmployeesAsync([a, b]))).Values.ToHashSet();
        Assert.True(expected.SetEquals(users));
        Assert.Equal(3, (await With((hr, _) => hr.GetPrimaryEmployeeIdsAsync([unit1, unit2], on))).Count);

        var existing = await With((hr, _) => hr.GetExistingEmployeeIdsAsync([a, Guid.NewGuid()]));
        Assert.Equal([a], existing);
        Assert.Equal(2, await _app.Sec(db => db.Users.CountAsync()));
    }

    public void Dispose() => _app.Dispose();
}
