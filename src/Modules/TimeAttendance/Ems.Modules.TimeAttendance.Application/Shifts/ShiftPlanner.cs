using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.TimeAttendance.Application.Shifts;

/// <summary>
/// Kiểm ca chính/ca bổ sung khi ghi phân ca (chốt 2026-12-11, <see cref="ShiftPlanning"/>): nạp ca đang hiệu lực của nhân viên (gồm ngày liền trước/sau
/// để bắt ca qua đêm), thêm từng ca mới vào bộ nhớ để các ca cùng lô cũng được kiểm với nhau.
/// </summary>
internal sealed class ShiftPlanner(ITimeDbContext db, ICurrentUser currentUser, IExclusiveSection exclusive)
{
    private readonly Dictionary<Guid, List<ShiftSlot>> slots = [];
    private readonly Dictionary<Guid, (WorkShift Shift, WorkShiftSettingKind Kind)> shifts = [];

    /// <summary>Chạy <paramref name="body"/> dưới khóa phân ca của công ty: hai lần phân ca song song không cùng xếp hai ca chính một ngày.</summary>
    public Task<T> ExclusiveAsync<T>(Func<Task<T>> body, CancellationToken cancellationToken) =>
        exclusive.RunAsync(db, $"TIME:ShiftPlanning:{currentUser.CompanyId:N}", body, cancellationToken);

    public async Task LoadAsync(IReadOnlyCollection<Guid> employees, DateOnly from, DateOnly to, IReadOnlySet<Guid>? ignore,
        CancellationToken cancellationToken)
    {
        var (first, last) = (from.AddDays(-1), to.AddDays(1));
        var rows = await db.ShiftAssignments.AsNoTracking()
            .Where(a => employees.Contains(a.EmployeeId) && a.Status == ShiftAssignmentStatus.Planned && a.WorkDate >= first && a.WorkDate <= last)
            .ToListAsync(cancellationToken);
        await LoadShiftsAsync(rows.Select(r => r.WorkShiftId), cancellationToken);
        foreach (var employee in employees) slots[employee] = [];
        foreach (var row in rows.Where(r => ignore is null || !ignore.Contains(r.Id)))
            slots[row.EmployeeId].Add(Slot(row.WorkShiftId, row.WorkDate));
    }

    public async Task LoadShiftsAsync(IEnumerable<Guid> shiftIds, CancellationToken cancellationToken)
    {
        var missing = shiftIds.Distinct().Where(id => !shifts.ContainsKey(id)).ToList();
        if (missing.Count == 0) return;
        var items = await db.WorkShifts.AsNoTracking().Where(s => missing.Contains(s.Id)).ToListAsync(cancellationToken);
        var kinds = await db.WorkShiftSettings.AsNoTracking().Where(k => missing.Contains(k.WorkShiftId))
            .ToDictionaryAsync(k => k.WorkShiftId, k => k.Kind, cancellationToken);
        foreach (var shift in items) shifts[shift.Id] = (shift, kinds.TryGetValue(shift.Id, out var kind) ? kind : WorkShiftSettingKind.Work);
    }

    public WorkShiftSettingKind KindOf(Guid shiftId) => shifts[shiftId].Kind;

    /// <summary>Lỗi nếu không xếp được; null = xếp được (chưa ghi).</summary>
    public Error? Check(Guid employeeId, Guid shiftId, DateOnly workDate) =>
        ShiftPlanning.Conflict(Slot(shiftId, workDate), slots.TryGetValue(employeeId, out var list) ? list : []);

    /// <summary>Ghi nhận ca vừa thêm để các ca sau trong cùng lô kiểm với nó.</summary>
    public void Accept(Guid employeeId, Guid shiftId, DateOnly workDate)
    {
        if (!slots.TryGetValue(employeeId, out var list)) slots[employeeId] = list = [];
        list.Add(Slot(shiftId, workDate));
    }

    private ShiftSlot Slot(Guid shiftId, DateOnly workDate)
    {
        var (shift, kind) = shifts[shiftId];
        return new ShiftSlot(workDate, shift.WindowOn(workDate), kind);
    }
}
