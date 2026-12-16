using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Payroll.Application.Policies;

// FR-PAY-001 (theo ngày hiệu lực, không hồi tố), FR-PAY-002 (công thức có phiên bản, chạy thử trước khi kích hoạt, người duyệt qua SYS).

[RequirePermission(PayrollPermissions.PolicyRead)]
public sealed record ListSalaryPoliciesQuery(string? Code) : IQuery<IReadOnlyList<SalaryPolicyDto>>;

/// <summary>Mã chưa có → phiên bản 1; mã đã có → phiên bản kế tiếp (nháp), phải hiệu lực sau phiên bản mới nhất.</summary>
[RequirePermission(PayrollPermissions.PolicyManage)]
public sealed record CreateSalaryPolicyCommand(string Code, DateOnly EffectiveFrom, string FormulaDefinition) : ICommand<SalaryPolicyDto>;

[RequirePermission(PayrollPermissions.PolicyManage)]
public sealed record UpdateSalaryPolicyCommand(Guid Id, byte[] RowVersion, DateOnly EffectiveFrom, string FormulaDefinition) : ICommand<SalaryPolicyDto>;

/// <summary>Một trường hợp kiểm thử: vị trí, số ngày có mặt, nghỉ hưởng lương, nghỉ không lương, giờ làm thêm đã duyệt, khoản phát sinh.</summary>
public sealed record PolicyTestCase(string PositionCode, int PresentDays, int PaidLeaveDays, int UnpaidLeaveDays, int ApprovedOvertimeMinutes,
    IReadOnlyDictionary<string, decimal>? Items);

/// <summary>FR-PAY-002: chạy thử trên dữ liệu kiểm thử; không lỗi → Tested (được trình kích hoạt). Đầu vào/kết quả ghi Audit_Log.</summary>
[RequirePermission(PayrollPermissions.PolicyManage)]
public sealed record TestSalaryPolicyCommand(Guid Id, byte[] RowVersion, IReadOnlyList<PolicyTestCase> Cases) : ICommand<PolicyTestRunDto>;

[RequirePermission(PayrollPermissions.PolicySubmit)]
public sealed record SubmitSalaryPolicyCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

internal sealed class CreateSalaryPolicyValidator : AbstractValidator<CreateSalaryPolicyCommand>
{
    public CreateSalaryPolicyValidator() => RuleFor(x => x.Code).RequiredText(30);
}

internal sealed class TestSalaryPolicyValidator : AbstractValidator<TestSalaryPolicyCommand>
{
    public TestSalaryPolicyValidator() => RuleFor(x => x.Cases).NotEmpty().WithMessage(_ => Texts.T("Cần ít nhất một trường hợp kiểm thử."));
}

internal sealed class PolicyHandlers(IPayrollDbContext db, ICurrentUser currentUser, IWorkflowModuleApi workflow) :
    IQueryHandler<ListSalaryPoliciesQuery, IReadOnlyList<SalaryPolicyDto>>,
    ICommandHandler<CreateSalaryPolicyCommand, SalaryPolicyDto>,
    ICommandHandler<UpdateSalaryPolicyCommand, SalaryPolicyDto>,
    ICommandHandler<TestSalaryPolicyCommand, PolicyTestRunDto>,
    ICommandHandler<SubmitSalaryPolicyCommand, WorkflowInstanceDto>
{
    public async Task<Result<IReadOnlyList<SalaryPolicyDto>>> Handle(ListSalaryPoliciesQuery query, CancellationToken cancellationToken)
    {
        var code = query.Code?.Trim();
        var items = await db.SalaryPolicies.AsNoTracking().Where(p => code == null || p.Code == code)
            .OrderBy(p => p.Code).ThenBy(p => p.VersionNumber).Select(SalaryPolicyMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<SalaryPolicyDto>>(items);
    }

    public async Task<Result<SalaryPolicyDto>> Handle(CreateSalaryPolicyCommand command, CancellationToken cancellationToken)
    {
        var formula = PayrollFormula.Parse(command.FormulaDefinition);
        if (formula.IsFailure) return formula.Error;
        var code = command.Code.Trim();
        var latest = await db.SalaryPolicies.Where(p => p.Code == code).OrderByDescending(p => p.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        if (latest is not null && command.EffectiveFrom <= latest.EffectiveFrom) return PayrollErrors.PolicyVersionOrder;

        var policy = SalaryPolicy.Create(currentUser.CompanyId, code, (latest?.VersionNumber ?? 0) + 1, command.EffectiveFrom, formula.Value);
        db.SalaryPolicies.Add(policy);
        await db.SaveChangesAsync(cancellationToken);
        return policy.ToDto();
    }

    public async Task<Result<SalaryPolicyDto>> Handle(UpdateSalaryPolicyCommand command, CancellationToken cancellationToken)
    {
        var policy = await db.SalaryPolicies.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (policy is null) return CommonErrors.NotFound(nameof(SalaryPolicy));
        var version = db.CheckAndTrackVersion(policy, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var formula = PayrollFormula.Parse(command.FormulaDefinition);
        if (formula.IsFailure) return formula.Error;
        if (await db.SalaryPolicies.AnyAsync(p => p.Code == policy.Code && p.VersionNumber < policy.VersionNumber && p.EffectiveFrom >= command.EffectiveFrom,
                cancellationToken))
            return PayrollErrors.PolicyVersionOrder;

        policy.Update(command.EffectiveFrom, formula.Value);
        await db.SaveChangesAsync(cancellationToken);
        return policy.ToDto();
    }

    public async Task<Result<PolicyTestRunDto>> Handle(TestSalaryPolicyCommand command, CancellationToken cancellationToken)
    {
        var policy = await db.SalaryPolicies.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (policy is null) return CommonErrors.NotFound(nameof(SalaryPolicy));
        var version = db.CheckAndTrackVersion(policy, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var formula = policy.Formula;
        var results = command.Cases.Select((c, i) =>
        {
            var days = Enumerable.Range(0, c.PresentDays).Select(d => new AttendanceDay(default, "Present", 0, null))
                .Concat(Enumerable.Range(0, c.PaidLeaveDays).Select(d => new AttendanceDay(default, "Leave", 0, formula.PaidLeaveTypes.FirstOrDefault() ?? "Annual")))
                .Concat(Enumerable.Range(0, c.UnpaidLeaveDays).Select(d => new AttendanceDay(default, "Leave", 0, "__UNPAID__")))
                .Append(new AttendanceDay(default, "Absent", c.ApprovedOvertimeMinutes, null)).ToList();
            var items = (c.Items ?? new Dictionary<string, decimal>()).Select(x => new PayrollItem(x.Key, x.Value)).ToList();
            var r = PayrollCalculator.Calculate(formula, c.PositionCode, days, items, []);
            return new PolicyTestResultDto(i + 1, r.PositionCode, r.Gross, r.Deductions, r.Net,
                r.Components.Select(x => new PayComponentDto(x.Code, x.Kind.ToString(), x.Amount)).ToList(),
                r.Errors.Select(e => LocalizedText.Render(e)!).ToList()); // B12: lỗi tính lương theo ngôn ngữ người xem
        }).ToList();

        var passed = results.All(r => r.Errors.Count == 0 && r.Net >= 0);
        if (passed) policy.MarkTested();
        db.RecordAccess("Salary_Policy", policy.Id, "Test_Run", new { passed, formulaHash = formula.Hash(), cases = command.Cases, results });
        await db.SaveChangesAsync(cancellationToken);
        return new PolicyTestRunDto(policy.ToDto(), passed, results);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitSalaryPolicyCommand command, CancellationToken cancellationToken) =>
        await db.SalaryPolicies.AnyAsync(p => p.Id == command.Id, cancellationToken)
            ? await workflow.SubmitAsync(PolicyWorkflow.Type, command.Id, cancellationToken)
            : CommonErrors.NotFound(nameof(SalaryPolicy));
}

/// <summary>
/// Kích hoạt chính sách qua SYS (Resource_Type = "Salary_Policy", FR-PAY-002 "người duyệt"): trình được khi Tested. Duyệt xong → Active và phiên bản
/// Active trước cùng mã kết thúc tại ngày bắt đầu của phiên bản mới (kỳ đã tính giữ Salary_Policy_ID cũ – không hồi tố).
/// </summary>
internal sealed class PolicyWorkflow(IPayrollDbContext db, ILogger<PolicyWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Salary_Policy";

    public string ResourceType => Type;

    public static string VersionOf(SalaryPolicy p) => p.WorkflowVersion();

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var policy = await db.SalaryPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == resourceId, cancellationToken);
        if (policy is null) return CommonErrors.NotFound(nameof(SalaryPolicy));
        if (policy.Status != SalaryPolicyStatus.Tested) return PayrollErrors.PolicyNotTested;
        return new WorkflowResourceSnapshot(VersionOf(policy), policy.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;
        var policy = await db.SalaryPolicies.FirstOrDefaultAsync(p => p.Id == completion.ResourceId, cancellationToken);
        if (policy is null || policy.Status != SalaryPolicyStatus.Tested) return;
        if (VersionOf(policy) != completion.ResourceVersion)
        {
            logger.LogWarning("Chính sách {PolicyId} đã đổi sau khi trình (quy trình {InstanceId}).", policy.Id, completion.InstanceId);
            return;
        }
        var active = await db.SalaryPolicies.Where(p => p.Code == policy.Code && p.Status == SalaryPolicyStatus.Active).ToListAsync(cancellationToken);
        // Chỉ kết thúc phiên bản bắt đầu trước; duyệt không theo thứ tự thì bản mới kết thúc tại ngày bắt đầu của bản sau đã hiệu lực.
        foreach (var previous in active.Where(p => p.EffectiveFrom < policy.EffectiveFrom)) previous.EndOn(policy.EffectiveFrom);
        policy.Activate();
        if (active.Where(p => p.EffectiveFrom > policy.EffectiveFrom).OrderBy(p => p.EffectiveFrom).FirstOrDefault() is { } next) policy.EndOn(next.EffectiveFrom);
        await db.SaveChangesAsync(cancellationToken);
    }
}
