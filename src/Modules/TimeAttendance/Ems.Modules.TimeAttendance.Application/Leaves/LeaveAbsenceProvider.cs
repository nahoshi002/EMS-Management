using Ems.Modules.Platform.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.TimeAttendance.Application.Leaves;

/// <summary>
/// Người duyệt vắng = có đơn nghỉ ĐÃ DUYỆT phủ (một phần) ngày trình (chốt 2026-11-28: trưởng vắng thì giao phó). Khoảng [đầu, cuối) – D16.
/// </summary>
internal sealed class LeaveAbsenceProvider(ITimeDbContext db) : IApproverAbsenceProvider
{
    public async Task<IReadOnlySet<Guid>> GetAbsentEmployeeIdsAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly day, CancellationToken cancellationToken = default)
    {
        if (employeeIds.Count == 0) return new HashSet<Guid>();
        var (from, to) = (EmsTime.StartOfLocalDayUtc(day), EmsTime.StartOfLocalDayUtc(day.AddDays(1)));
        var absent = await db.LeaveRequests.AsNoTracking()
            .Where(l => employeeIds.Contains(l.EmployeeId) && l.Status == LeaveRequestStatus.Approved && l.StartAt < to && l.EndAt > from)
            .Select(l => l.EmployeeId).Distinct().ToListAsync(cancellationToken);
        return absent.ToHashSet();
    }
}
