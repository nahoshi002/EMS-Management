using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Payroll.Application.Periods;

// API-PAY-01..07 · FR-PAY-003 (tính, lưu đầu vào), FR-PAY-004 (chênh lệch, bất thường, duyệt – cấm tự duyệt cuối), FR-PAY-006 (phiếu lương),
// FR-PAY-008 (quỹ lương theo đơn vị), BR-PAY-01 (bảng đã duyệt không sửa trực tiếp).

[RequirePermission(PayrollPermissions.PeriodRead)]
/// <summary>Search: theo mã bảng lương.</summary>
/// <param name="InProgress">Chưa chi đủ và chưa đóng – thẻ trang chủ PAY.Periods_In_Progress.</param>
public sealed record ListPayrollPeriodsQuery(PageRequest Page, PayrollPeriodStatus? Status, string? Search = null, bool InProgress = false)
    : IQuery<PagedResult<PayrollPeriodViewDto>>;

[RequirePermission(PayrollPermissions.PeriodRead)]
public sealed record GetPayrollPeriodQuery(Guid Id) : IQuery<PayrollPeriodViewDto>;

/// <summary>API-PAY-02: kỳ nháp từ kỳ công đã khóa và chính sách Active hiệu lực tại ngày đầu kỳ công.</summary>
[RequirePermission(PayrollPermissions.PeriodManage)]
public sealed record CreatePayrollPeriodCommand(string Code, string AttendancePeriodCode, string SalaryPolicyCode) : ICommand<PayrollPeriodDto>;

/// <summary>Rà soát A3: hủy bảng lương nháp (có lý do, If-Match) – kỳ công của nó được dùng cho bảng lương mới. Bảng đã duyệt không hủy.</summary>
[RequirePermission(PayrollPermissions.PeriodManage)]
public sealed record CancelPayrollPeriodCommand(Guid PeriodId, byte[] RowVersion, string Reason) : ICommand<PayrollPeriodDto>;

internal sealed class CancelPayrollPeriodValidator : AbstractValidator<CancelPayrollPeriodCommand>
{
    public CancelPayrollPeriodValidator() => RuleFor(x => x.Reason).Reason();
}

/// <summary>API-PAY-04: đổi chính sách (chỉ kỳ nháp, If-Match); phải tính lại.</summary>
[RequirePermission(PayrollPermissions.PeriodManage)]
public sealed record UpdatePayrollPeriodCommand(Guid Id, byte[] RowVersion, string SalaryPolicyCode) : ICommand<PayrollPeriodDto>;

public sealed record PayrollItemInput(Guid EmployeeId, string Code, decimal Amount, string? Note);

/// <summary>Khoản phát sinh của kỳ (thưởng, khấu trừ khác) – thay toàn bộ khoản của các nhân viên có trong danh sách (FR-PAY-003).</summary>
[RequirePermission(PayrollPermissions.PeriodManage)]
public sealed record SetPayrollItemsCommand(Guid PeriodId, IReadOnlyList<PayrollItemInput> Items) : ICommand<int>;

internal sealed class SetPayrollItemsValidator : FluentValidation.AbstractValidator<SetPayrollItemsCommand>
{
    public SetPayrollItemsValidator() => RuleFor(x => x.Items).NotNull().WithMessage(_ => Texts.T("Thiếu danh sách khoản phát sinh (items)."));
}

[RequirePermission(PayrollPermissions.PeriodManage)]
public sealed record CalculatePayrollPeriodCommand(Guid PeriodId) : ICommand<PayrollCalculationDto>;

[RequirePermission(PayrollPermissions.LineRead)]
public sealed record ListPayrollLinesQuery(Guid PeriodId) : IQuery<IReadOnlyList<PayrollLineDetailDto>>;

/// <summary>FR-PAY-004: so kỳ trước gần nhất đã duyệt, đánh dấu bất thường.</summary>
[RequirePermission(PayrollPermissions.LineRead)]
public sealed record ReviewPayrollPeriodQuery(Guid PeriodId) : IQuery<PayrollReviewDto>;

/// <summary>API-PAY-05: trình duyệt bảng lương (202) – SYS cấm người lập tự duyệt cuối (FR-PAY-004).</summary>
[RequirePermission(PayrollPermissions.PeriodSubmit)]
public sealed record SubmitPayrollPeriodCommand(Guid PeriodId) : ICommand<WorkflowInstanceDto>;

/// <summary>API-PAY-07: khóa kỳ khi đã chi đủ và không còn điều chỉnh chờ duyệt.</summary>
[RequirePermission(PayrollPermissions.PeriodClose)]
public sealed record ClosePayrollPeriodCommand(Guid PeriodId, byte[] RowVersion) : ICommand<PayrollPeriodDto>;

/// <summary>API-PAY-06: quỹ lương theo đơn vị (FR-PAY-008), trong phạm vi quyền xem lương.</summary>
[RequirePermission(PayrollPermissions.PeriodReport)]
public sealed record GetPayrollReportQuery(Guid PeriodId, bool Export) : IQuery<PayrollReportDto>;

/// <summary>FR-PAY-006: phiếu lương của chính mình (kỳ đã duyệt); mỗi lượt xem ghi Audit_Log.</summary>
[RequirePermission(PayrollPermissions.PayslipRead)]
public sealed record GetMyPayslipsQuery : IQuery<IReadOnlyList<PayslipDto>>;

internal sealed class CreatePayrollPeriodValidator : AbstractValidator<CreatePayrollPeriodCommand>
{
    public CreatePayrollPeriodValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.AttendancePeriodCode).RequiredText(30);
        RuleFor(x => x.SalaryPolicyCode).RequiredText(30);
    }
}

internal sealed class PeriodHandlers(
    IPayrollDbContext db,
    ICurrentUser currentUser,
    PayAccess access,
    PayrollEngine engine,
    IAttendanceModuleApi attendance,
    IHumanResourceModuleApi humanResource,
    IOrganizationModuleApi organization,
    ISecurityModuleApi security,
    IWorkflowModuleApi workflow,
    ISerialNumberLock serial,
    TimeProvider clock) :
    IQueryHandler<ListPayrollPeriodsQuery, PagedResult<PayrollPeriodViewDto>>,
    IQueryHandler<GetPayrollPeriodQuery, PayrollPeriodViewDto>,
    ICommandHandler<CreatePayrollPeriodCommand, PayrollPeriodDto>,
    ICommandHandler<CancelPayrollPeriodCommand, PayrollPeriodDto>,
    ICommandHandler<UpdatePayrollPeriodCommand, PayrollPeriodDto>,
    ICommandHandler<SetPayrollItemsCommand, int>,
    ICommandHandler<CalculatePayrollPeriodCommand, PayrollCalculationDto>,
    IQueryHandler<ListPayrollLinesQuery, IReadOnlyList<PayrollLineDetailDto>>,
    IQueryHandler<ReviewPayrollPeriodQuery, PayrollReviewDto>,
    ICommandHandler<SubmitPayrollPeriodCommand, WorkflowInstanceDto>,
    ICommandHandler<ClosePayrollPeriodCommand, PayrollPeriodDto>,
    IQueryHandler<GetPayrollReportQuery, PayrollReportDto>,
    IQueryHandler<GetMyPayslipsQuery, IReadOnlyList<PayslipDto>>
{
    private static readonly SortMap<PayrollPeriod> Sort = new SortMap<PayrollPeriod>()
        .Add("code", p => p.Code).Add("status", p => p.Status).Add("createdAt", p => p.CreatedAt).Default("-createdAt");

    public async Task<Result<PagedResult<PayrollPeriodViewDto>>> Handle(ListPayrollPeriodsQuery query, CancellationToken cancellationToken)
    {
        var page = await db.PayrollPeriods.AsNoTracking().WhereIf(query.Status.HasValue, p => p.Status == query.Status)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), p => p.Code.Contains(query.Search!.Trim()))
            .WhereIf(query.InProgress, p => p.Status != PayrollPeriodStatus.Closed && p.Status != PayrollPeriodStatus.Paid
                                            && p.Status != PayrollPeriodStatus.Cancelled)
            .ToPageAsync(query.Page, Sort, PayrollPeriodMappings.Projection, cancellationToken);
        if (page.IsFailure) return page.Error;
        var pending = await workflow.GetPendingResourceIdsAsync(PeriodWorkflow.Type, page.Value.Items.Select(p => p.Id).ToList(), cancellationToken);
        return new PagedResult<PayrollPeriodViewDto>(page.Value.Items.Select(p => PayrollPeriodViewDto.From(p, pending.Contains(p.Id))).ToList(),
            page.Value.PageNumber, page.Value.PageSize, page.Value.TotalCount) { Fields = page.Value.Fields };
    }

    public async Task<Result<PayrollPeriodViewDto>> Handle(GetPayrollPeriodQuery query, CancellationToken cancellationToken)
    {
        var period = await db.PayrollPeriods.AsNoTracking().Where(p => p.Id == query.Id).Select(PayrollPeriodMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var pending = await workflow.GetPendingResourceIdsAsync(PeriodWorkflow.Type, [period.Id], cancellationToken);
        return PayrollPeriodViewDto.From(period, pending.Count > 0);
    }

    public async Task<Result<PayrollPeriodDto>> Handle(CreatePayrollPeriodCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.PayrollPeriods.AnyAsync(p => p.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(PayrollPeriod), code);
        var locked = await attendance.GetLockedPeriodAsync(command.AttendancePeriodCode, cancellationToken);
        if (locked is null) return PayrollErrors.AttendanceNotLocked;
        var policy = await ApplicablePolicyAsync(command.SalaryPolicyCode, locked.StartDate, cancellationToken);
        if (policy is null) return PayrollErrors.PolicyNotApplicable;

        // Rà soát A3: một kỳ công đã khóa (mọi phiên bản cùng mã) chỉ gắn một bảng lương chưa hủy – chống trả lương hai lần. Kiểm + ghi chạy độc quyền
        // theo mã kỳ công để hai yêu cầu song song không cùng qua.
        var versions = await attendance.GetPeriodVersionIdsAsync(locked.Code, cancellationToken);
        return await serial.RunExclusiveAsync(db, $"PAY-ATTENDANCE:{currentUser.CompanyId:N}:{locked.Code}", async () =>
        {
            var used = await db.PayrollPeriods.AsNoTracking()
                .Where(p => versions.Contains(p.AttendancePeriodId) && p.Status != PayrollPeriodStatus.Cancelled)
                .Select(p => p.Code).FirstOrDefaultAsync(cancellationToken);
            if (used is not null) return (Result<PayrollPeriodDto>)PayrollErrors.AttendanceInUse(used);
            var period = PayrollPeriod.Create(currentUser.CompanyId, code, locked.PeriodId, policy.Id);
            db.PayrollPeriods.Add(period);
            await db.SaveChangesAsync(cancellationToken);
            return period.ToDto();
        }, cancellationToken);
    }

    public async Task<Result<PayrollPeriodDto>> Handle(CancelPayrollPeriodCommand command, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PeriodManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var period = await db.PayrollPeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var version = db.CheckAndTrackVersion(period, command.RowVersion);
        if (version.IsFailure) return version.Error;
        period.Cancel(); // chỉ kỳ nháp (BR-PAY-01)
        db.RecordAccess("Payroll_Period", period.Id, "Cancel", new { period.Code, reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return period.ToDto();
    }

    public async Task<Result<PayrollPeriodDto>> Handle(UpdatePayrollPeriodCommand command, CancellationToken cancellationToken)
    {
        var period = await db.PayrollPeriods.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var version = db.CheckAndTrackVersion(period, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var info = await attendance.GetPeriodAsync(period.AttendancePeriodId, cancellationToken);
        var policy = info is null ? null : await ApplicablePolicyAsync(command.SalaryPolicyCode, info.StartDate, cancellationToken);
        if (policy is null) return PayrollErrors.PolicyNotApplicable;
        period.UseInputs(period.AttendancePeriodId, policy.Id);
        await db.SaveChangesAsync(cancellationToken);
        return period.ToDto();
    }

    public async Task<Result<int>> Handle(SetPayrollItemsCommand command, CancellationToken cancellationToken)
    {
        var period = await db.PayrollPeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        period.EnsureDraft();
        var employees = command.Items.Select(i => i.EmployeeId).Distinct().ToList();
        var existing = await humanResource.GetExistingEmployeeIdsAsync(employees, cancellationToken);
        var scope = await access.EmployeesAsync(PayrollPermissions.PeriodManage, cancellationToken);
        var lines = (await db.PayrollLines.Where(l => l.PayrollPeriodId == period.Id && employees.Contains(l.EmployeeId)).ToListAsync(cancellationToken))
            .GroupBy(l => l.EmployeeId).ToDictionary(g => g.Key, g => g.First());
        foreach (var employee in employees)
        {
            if (!existing.Contains(employee)) return CommonErrors.ReferenceNotFound("Employee", "employeeId");
            if (scope is not null && !scope.Contains(employee)) return CommonErrors.NotFound("Employee");
            var line = lines.GetValueOrDefault(employee);
            if (line is null)
            {
                line = PayrollLine.Create(currentUser.CompanyId, period.Id, employee);
                db.PayrollLines.Add(line);
            }
            line.SetItems(command.Items.Where(i => i.EmployeeId == employee)
                .Select(i => new PayrollItem(i.Code.Trim().ToUpperInvariant(), i.Amount, i.Note)).ToList());
        }
        db.LockForUpdate(period);
        await db.SaveChangesAsync(cancellationToken);
        return command.Items.Count;
    }

    public async Task<Result<PayrollCalculationDto>> Handle(CalculatePayrollPeriodCommand command, CancellationToken cancellationToken)
    {
        var companyWide = await access.RequireCompanyWideAsync(PayrollPermissions.PeriodManage, cancellationToken);
        if (companyWide.IsFailure) return companyWide.Error;
        var period = await db.PayrollPeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var result = await engine.CalculateAsync(period, cancellationToken);
        if (result.IsFailure) return result.Error;
        await db.SaveChangesAsync(cancellationToken);
        var lines = await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == period.Id).ToListAsync(cancellationToken);
        var info = await attendance.GetPeriodAsync(period.AttendancePeriodId, cancellationToken);
        return new PayrollCalculationDto(period.Id, result.Value.Lines, result.Value.Errors, lines.Sum(l => l.GrossAmount), lines.Sum(l => l.NetAmount),
            info?.VersionNumber ?? 0);
    }

    public async Task<Result<IReadOnlyList<PayrollLineDetailDto>>> Handle(ListPayrollLinesQuery query, CancellationToken cancellationToken)
    {
        if (!await db.PayrollPeriods.AnyAsync(p => p.Id == query.PeriodId, cancellationToken)) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var lines = await VisibleLinesAsync(query.PeriodId, PayrollPermissions.LineRead, cancellationToken);
        return Result.Success<IReadOnlyList<PayrollLineDetailDto>>(await DetailsAsync(lines, cancellationToken));
    }

    public async Task<Result<PayrollReviewDto>> Handle(ReviewPayrollPeriodQuery query, CancellationToken cancellationToken)
    {
        var period = await db.PayrollPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var policy = await db.SalaryPolicies.AsNoTracking().FirstAsync(p => p.Id == period.SalaryPolicyId, cancellationToken);
        // Kỳ trước = kỳ đã duyệt gần nhất có kỳ công bắt đầu trước kỳ công của kỳ này.
        var start = (await attendance.GetPeriodAsync(period.AttendancePeriodId, cancellationToken))?.StartDate;
        PayrollPeriod? previous = null;
        DateOnly? previousStart = null;
        foreach (var candidate in await db.PayrollPeriods.AsNoTracking().Where(p => p.Id != period.Id && p.Status != PayrollPeriodStatus.Draft
                                                                                          && p.Status != PayrollPeriodStatus.Cancelled)
                     .ToListAsync(cancellationToken))
        {
            var candidateStart = (await attendance.GetPeriodAsync(candidate.AttendancePeriodId, cancellationToken))?.StartDate;
            if (candidateStart is null || start is null || candidateStart >= start || candidateStart <= previousStart) continue;
            (previous, previousStart) = (candidate, candidateStart);
        }
        var lines = await VisibleLinesAsync(period.Id, PayrollPermissions.LineRead, cancellationToken);
        var before = previous is null ? new Dictionary<Guid, decimal>()
            : await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == previous.Id).ToDictionaryAsync(l => l.EmployeeId, l => l.NetAmount, cancellationToken);
        var codes = (await humanResource.GetEmployeeContactsAsync(lines.Select(l => l.EmployeeId).ToList(), DateOnly.FromDateTime(DateTime.UnixEpoch),
            cancellationToken)).ToDictionary(c => c.EmployeeId, c => c.Code);
        var threshold = policy.Formula.AnomalyChangeRatio;

        var rows = lines.Select(l =>
        {
            var flags = new List<string>();
            var snapshot = l.Snapshot;
            if (snapshot.Errors.Count > 0) flags.Add("CALCULATION_ERROR");
            if (snapshot.FormulaHash is null) flags.Add("NOT_CALCULATED");
            if (l.NetAmount <= 0) flags.Add("NET_NOT_POSITIVE");
            decimal? prev = before.TryGetValue(l.EmployeeId, out var p) ? p : null;
            if (previous is not null && prev is null) flags.Add("NEW_IN_PERIOD");
            if (prev is { } x && x != 0 && Math.Abs(l.NetAmount - x) / Math.Abs(x) > threshold) flags.Add("CHANGE_OVER_THRESHOLD");
            return new PayrollReviewRowDto(l.EmployeeId, codes.GetValueOrDefault(l.EmployeeId), l.NetAmount, prev, prev is null ? null : l.NetAmount - prev, flags);
        }).OrderByDescending(r => r.Flags.Count).ThenBy(r => r.EmployeeCode).ToList();
        return new PayrollReviewDto(period.Id, previous?.Code, rows);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitPayrollPeriodCommand command, CancellationToken cancellationToken) =>
        await db.PayrollPeriods.AnyAsync(p => p.Id == command.PeriodId, cancellationToken)
            ? await workflow.SubmitAsync(PeriodWorkflow.Type, command.PeriodId, cancellationToken)
            : CommonErrors.NotFound(nameof(PayrollPeriod));

    public async Task<Result<PayrollPeriodDto>> Handle(ClosePayrollPeriodCommand command, CancellationToken cancellationToken)
    {
        var period = await db.PayrollPeriods.FirstOrDefaultAsync(p => p.Id == command.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var version = db.CheckAndTrackVersion(period, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var lineIds = db.PayrollLines.Where(l => l.PayrollPeriodId == period.Id).Select(l => l.Id);
        if (await db.PayrollAdjustments.AnyAsync(a => a.Status == PayrollAdjustmentStatus.Draft && lineIds.Contains(a.PayrollLineId), cancellationToken))
            return PayrollErrors.PeriodNotPaid;
        period.Close();
        db.RecordAccess("Payroll_Period", period.Id, "Close", new { period.Code });
        await db.SaveChangesAsync(cancellationToken);
        return period.ToDto();
    }

    public async Task<Result<PayrollReportDto>> Handle(GetPayrollReportQuery query, CancellationToken cancellationToken)
    {
        var period = await db.PayrollPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.PeriodId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        var lines = await VisibleLinesAsync(period.Id, PayrollPermissions.LineRead, cancellationToken);
        var info = await attendance.GetPeriodAsync(period.AttendancePeriodId, cancellationToken);
        var end = info?.EndDate ?? clock.GetLocalToday();
        var placements = new Dictionary<Guid, Guid?>();
        foreach (var line in lines) placements[line.EmployeeId] = (await humanResource.GetPrimaryPlacementAsync(line.EmployeeId, end, cancellationToken))?.DepartmentId;
        var departments = await organization.GetDepartmentsAsync(placements.Values.OfType<Guid>().Distinct().ToList(), cancellationToken);

        var rows = lines.GroupBy(l => placements[l.EmployeeId]).Select(g =>
        {
            var d = g.Key is { } id ? departments.GetValueOrDefault(id) : null;
            return new PayrollDepartmentRowDto(g.Key, d?.Code, d?.Name, g.Count(), g.Sum(l => l.GrossAmount), g.Sum(l => l.DeductionAmount), g.Sum(l => l.NetAmount));
        }).OrderBy(r => r.DepartmentCode).ToList();

        if (query.Export)
        {
            db.RecordAccess("Payroll_Report", period.Id, "Export", new { period.Code });
            await db.SaveChangesAsync(cancellationToken);
        }
        return new PayrollReportDto(period.Id, period.Code, period.Status.ToString(), lines.Count, lines.Sum(l => l.GrossAmount),
            lines.Sum(l => l.DeductionAmount), lines.Sum(l => l.NetAmount), rows);
    }

    public async Task<Result<IReadOnlyList<PayslipDto>>> Handle(GetMyPayslipsQuery query, CancellationToken cancellationToken)
    {
        var employee = await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        if (employee is null) return Result.Success<IReadOnlyList<PayslipDto>>([]);
        var rows = await (from l in db.PayrollLines.AsNoTracking()
                          join p in db.PayrollPeriods.AsNoTracking() on l.PayrollPeriodId equals p.Id
                          where l.EmployeeId == employee && p.Status != PayrollPeriodStatus.Draft && p.Status != PayrollPeriodStatus.Cancelled
                          orderby p.CreatedAt descending
                          select new { l, p.Code, p.Status }).ToListAsync(cancellationToken);
        var details = await DetailsAsync(rows.Select(r => r.l).ToList(), cancellationToken);
        db.RecordAccess("Payslip", employee, "View", new { periods = rows.Select(r => r.Code) });
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PayslipDto>>(rows.Select((r, i) => new PayslipDto(r.Code, r.Status.ToString(), details[i])).ToList());
    }

    private async Task<SalaryPolicy?> ApplicablePolicyAsync(string code, DateOnly date, CancellationToken cancellationToken) =>
        (await db.SalaryPolicies.AsNoTracking().Where(p => p.Code == code.Trim() && p.Status == SalaryPolicyStatus.Active).ToListAsync(cancellationToken))
        .FirstOrDefault(p => p.AppliesOn(date));

    private async Task<List<PayrollLine>> VisibleLinesAsync(Guid periodId, string permission, CancellationToken cancellationToken)
    {
        var allowed = await access.EmployeesAsync(permission, cancellationToken);
        return await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == periodId)
            .WhereIf(allowed is not null, l => allowed!.Contains(l.EmployeeId)).ToListAsync(cancellationToken);
    }

    private async Task<List<PayrollLineDetailDto>> DetailsAsync(IReadOnlyList<PayrollLine> lines, CancellationToken cancellationToken)
    {
        var contacts = (await humanResource.GetEmployeeContactsAsync(lines.Select(l => l.EmployeeId).Distinct().ToList(), DateOnly.FromDateTime(DateTime.UnixEpoch),
            cancellationToken)).ToDictionary(c => c.EmployeeId);
        return lines.Select(l =>
        {
            var s = l.Snapshot;
            var c = contacts.GetValueOrDefault(l.EmployeeId);
            return new PayrollLineDetailDto(l.Id, l.PayrollPeriodId, l.EmployeeId, c?.Code, c?.Name, l.GrossAmount, l.DeductionAmount, l.NetAmount,
                s.PositionCode, s.BaseSalary, s.PaidDays, s.OvertimeMinutes, s.AttendancePeriodCode, s.AttendanceVersion, s.SalaryPolicyCode,
                s.SalaryPolicyVersion, s.Components.Select(x => new PayComponentDto(x.Code, x.Kind.ToString(), x.Amount)).ToList(),
                s.Errors.Select(e => LocalizedText.Render(e)!).ToList()); // B12: lỗi tính lương lưu dạng đa ngôn ngữ
        }).OrderBy(d => d.EmployeeCode).ToList();
    }
}

public static class PayrollReportCsv
{
    public static byte[] Write(PayrollReportDto report) =>
        Csv.Write(new[] { new[] { "Payroll_Period_Code", "Department_Code", "Department_Name", "So_Nhan_Vien", "Payroll_Line_Gross_Amount",
                "Payroll_Line_Deduction_Amount", "Payroll_Line_Net_Amount" } }
            .Concat(report.Departments.Select(d => new[]
            {
                report.Code, d.DepartmentCode ?? "(không xác định)", d.DepartmentName, d.Employees.ToString(), d.Gross.ToString("0.####"),
                d.Deductions.ToString("0.####"), d.Net.ToString("0.####"),
            })));
}

/// <summary>
/// Bảng lương là hồ sơ nguồn quy trình duyệt (Resource_Type = "Payroll_Period", FR-PAY-004). Trình được khi nháp, có dòng, mọi dòng đã tính không lỗi
/// đúng phiên bản công đang khóa và công thức của kỳ, điều chỉnh mang sang vẫn chưa hạch toán ở kỳ khác. Duyệt xong → Approved (bất biến) và điều
/// chỉnh mang sang chuyển Applied (kỳ này là kỳ hạch toán).
/// </summary>
internal sealed class PeriodWorkflow(IPayrollDbContext db, PayrollEngine engine, ILogger<PeriodWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Payroll_Period";

    public string ResourceType => Type;

    public static string VersionOf(PayrollPeriod p) => p.WorkflowVersion();

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var period = await db.PayrollPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == resourceId, cancellationToken);
        if (period is null) return CommonErrors.NotFound(nameof(PayrollPeriod));
        if (!period.IsDraft) return PayrollErrors.PeriodNotDraft;
        var ready = await ReadyAsync(period, cancellationToken);
        if (ready.IsFailure) return ready.Error;
        return new WorkflowResourceSnapshot(VersionOf(period), period.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;
        var period = await db.PayrollPeriods.FirstOrDefaultAsync(p => p.Id == completion.ResourceId, cancellationToken);
        if (period is null || !period.IsDraft) return;
        if (VersionOf(period) != completion.ResourceVersion || (await ReadyAsync(period, cancellationToken)).IsFailure)
        {
            logger.LogWarning("Bảng lương {PeriodId} đã đổi hoặc đầu vào đã đổi sau khi trình (quy trình {InstanceId}).", period.Id, completion.InstanceId);
            return;
        }
        var carried = (await db.PayrollLines.Where(l => l.PayrollPeriodId == period.Id).ToListAsync(cancellationToken))
            .SelectMany(l => l.Snapshot.Adjustments.Select(a => a.AdjustmentId)).ToList();
        foreach (var adjustment in await db.PayrollAdjustments.Where(a => carried.Contains(a.Id)).ToListAsync(cancellationToken)) adjustment.MarkApplied();
        // Chốt C7: thực lĩnh âm không chi (lô chỉ lấy thực lĩnh dương) – chuyển thành khoản trừ ở kỳ lương kế tiếp của nhân viên.
        foreach (var negative in await db.PayrollLines.Where(l => l.PayrollPeriodId == period.Id && l.NetAmount < 0).ToListAsync(cancellationToken))
            db.PayrollAdjustments.Add(PayrollAdjustment.CarryNegativeNet(period.CompanyId, negative.Id, negative.NetAmount, period.Code));
        period.Approve();
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Result> ReadyAsync(PayrollPeriod period, CancellationToken cancellationToken)
    {
        var inputs = await engine.InputsAsync(period, cancellationToken);
        if (inputs.IsFailure) return inputs.Error;
        var lines = await db.PayrollLines.AsNoTracking().Where(l => l.PayrollPeriodId == period.Id).ToListAsync(cancellationToken);
        var hash = inputs.Value.Policy.Formula.Hash();
        if (lines.Count == 0 || inputs.Value.Locked.PeriodId != period.AttendancePeriodId) return PayrollErrors.PeriodNotCalculated;
        var snapshots = lines.Select(l => l.Snapshot).ToList();
        if (snapshots.Any(s => !s.IsCalculated || s.FormulaHash != hash || s.AttendancePeriodId != period.AttendancePeriodId))
            return PayrollErrors.PeriodNotCalculated;
        var carried = snapshots.SelectMany(s => s.Adjustments.Select(a => a.AdjustmentId)).ToList();
        if (carried.Count > 0 && await db.PayrollAdjustments.CountAsync(a => carried.Contains(a.Id) && a.Status == PayrollAdjustmentStatus.Approved,
                cancellationToken) != carried.Count)
            return PayrollErrors.PeriodNotCalculated;
        return Result.Success();
    }
}
