using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Payroll.Application.Periods;

/// <summary>
/// Tính kỳ lương (FR-PAY-003, SQ03 "Đọc công hợp đồng và chính sách – Đầu vào có phiên bản – Lưu kết quả và ảnh chụp đầu vào").
/// Nguồn: phiên bản kỳ công ĐANG KHÓA mới nhất cùng mã (TIME), chính sách của kỳ, vị trí công tác chính cuối kỳ (HR → mã vị trí ORG),
/// khoản phát sinh đã nhập, điều chỉnh đã duyệt chưa hạch toán của kỳ khác (kỳ này là kỳ hạch toán – FR-PAY-005).
/// </summary>
internal sealed class PayrollEngine(
    IPayrollDbContext db,
    ICurrentUser currentUser,
    IAttendanceModuleApi attendance,
    IHumanResourceModuleApi humanResource,
    IOrganizationModuleApi organization)
{
    public sealed record Inputs(AttendancePeriodInfo AttendancePeriod, LockedAttendancePeriod Locked, SalaryPolicy Policy);

    /// <summary>Phiên bản kỳ công đang khóa mới nhất cùng mã với kỳ công của bảng lương.</summary>
    public async Task<Result<Inputs>> InputsAsync(PayrollPeriod period, CancellationToken cancellationToken)
    {
        var info = await attendance.GetPeriodAsync(period.AttendancePeriodId, cancellationToken);
        if (info is null) return PayrollErrors.AttendanceNotLocked;
        var locked = await attendance.GetLockedPeriodAsync(info.Code, cancellationToken);
        if (locked is null) return PayrollErrors.AttendanceNotLocked;
        var current = await attendance.GetPeriodAsync(locked.PeriodId, cancellationToken);
        var policy = await db.SalaryPolicies.FirstOrDefaultAsync(p => p.Id == period.SalaryPolicyId, cancellationToken);
        if (policy is null || policy.Status != SalaryPolicyStatus.Active) return PayrollErrors.PolicyNotApplicable;
        return new Inputs(current!, locked, policy);
    }

    public async Task<Result<(int Lines, int Errors)>> CalculateAsync(PayrollPeriod period, CancellationToken cancellationToken)
    {
        period.EnsureDraft();
        var inputs = await InputsAsync(period, cancellationToken);
        if (inputs.IsFailure) return inputs.Error;
        var (info, locked, policy) = inputs.Value;
        var formula = policy.Formula;

        var lines = await db.PayrollLines.Where(l => l.PayrollPeriodId == period.Id).ToListAsync(cancellationToken);
        var employees = locked.Rows.Select(r => r.EmployeeId).Concat(lines.Select(l => l.EmployeeId)).Distinct().ToList();

        // Vị trí công tác chính cuối kỳ → mã vị trí (bậc lương theo vị trí).
        var found = await humanResource.GetPrimaryPlacementsAsync(employees, info.EndDate, cancellationToken);
        var placements = employees.ToDictionary(e => e, e => found.GetValueOrDefault(e)?.PositionId);
        var positions = await organization.GetPositionsAsync(placements.Values.OfType<Guid>().Distinct().ToList(), cancellationToken);

        // Điều chỉnh đã duyệt của kỳ gốc khác, chưa hạch toán.
        var carried = await (from a in db.PayrollAdjustments
                             join l in db.PayrollLines on a.PayrollLineId equals l.Id
                             where a.Status == PayrollAdjustmentStatus.Approved && l.PayrollPeriodId != period.Id && employees.Contains(l.EmployeeId)
                             select new { l.EmployeeId, Adjustment = new CarriedAdjustment(a.Id, l.Id, a.Amount) }).ToListAsync(cancellationToken);

        var errors = 0;
        var lineOf = lines.GroupBy(l => l.EmployeeId).ToDictionary(g => g.Key, g => g.First());
        foreach (var employee in employees)
        {
            var line = lineOf.GetValueOrDefault(employee);
            if (line is null)
            {
                line = PayrollLine.Create(currentUser.CompanyId, period.Id, employee);
                db.PayrollLines.Add(line);
            }
            var snapshot = line.Snapshot with
            {
                AttendancePeriodId = locked.PeriodId, AttendancePeriodCode = locked.Code, AttendanceVersion = locked.VersionNumber,
                SalaryPolicyId = policy.Id, SalaryPolicyCode = policy.Code, SalaryPolicyVersion = policy.VersionNumber, FormulaHash = formula.Hash(),
                Days = locked.Rows.Where(r => r.EmployeeId == employee)
                    .Select(r => new AttendanceDay(r.WorkDate, r.Status, r.ApprovedOvertimeMinutes, r.LeaveType)).ToList(),
                Adjustments = carried.Where(c => c.EmployeeId == employee).Select(c => c.Adjustment).ToList(),
            };
            var position = placements[employee] is { } p && positions.TryGetValue(p, out var info2) ? info2.Code : null;
            var result = PayrollCalculator.Calculate(formula, position, snapshot.Days, snapshot.Items, snapshot.Adjustments);
            line.ApplyResult(snapshot, result);
            if (result.Errors.Count > 0) errors++;
        }

        period.UseInputs(locked.PeriodId, policy.Id);
        db.LockForUpdate(period);
        return (employees.Count, errors);
    }
}
