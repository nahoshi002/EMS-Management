using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.HumanResource.Application.Personnel;

// FR-HR-002 (tiếp nhận và thử việc), UAT-017 – chốt 2026-11-13: bảng mở rộng Employee_Probation + Onboarding_Task.

[RequirePermission(HumanResourcePermissions.Probation.Read)]
public sealed record ListProbationsQuery(EmployeeProbationStatus? Status, Guid? EmployeeId, int? EndingWithinDays, bool Mine)
    : IQuery<IReadOnlyList<EmployeeProbationViewDto>>;

[RequirePermission(HumanResourcePermissions.Probation.Read)]
public sealed record GetProbationQuery(Guid Id) : IQuery<EmployeeProbationViewDto>;

[RequirePermission(HumanResourcePermissions.Probation.Manage)]
public sealed record OpenProbationCommand(Guid EmployeeId, Guid MentorEmployeeId, DateOnly StartDate, DateOnly PlannedEndDate)
    : ICommand<EmployeeProbationViewDto>;

[RequirePermission(HumanResourcePermissions.Probation.Manage)]
public sealed record UpdateProbationCommand(Guid Id, byte[] RowVersion, Guid MentorEmployeeId, DateOnly PlannedEndDate, string? Reason)
    : ICommand<EmployeeProbationViewDto>;

[RequirePermission(HumanResourcePermissions.Probation.Manage)]
public sealed record ConcludeProbationCommand(Guid Id, byte[] RowVersion, Guid DecisionId, Guid? EvaluationId) : ICommand<ProbationConclusionDto>;

[RequirePermission(HumanResourcePermissions.Probation.Manage)]
public sealed record CancelProbationCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<EmployeeProbationViewDto>;

/// <summary>Người phụ trách việc hoặc nhân sự có quyền quản lý thử việc đánh dấu xong (kèm bằng chứng DOC).</summary>
[RequirePermission(HumanResourcePermissions.Probation.Read)]
public sealed record CompleteOnboardingTaskCommand(Guid Id, byte[] RowVersion, Guid EvidenceDocumentId) : ICommand<OnboardingTaskDto>;

[RequirePermission(HumanResourcePermissions.Probation.Manage)]
public sealed record WaiveOnboardingTaskCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<OnboardingTaskDto>;

internal sealed class OpenProbationValidator : AbstractValidator<OpenProbationCommand>
{
    public OpenProbationValidator()
    {
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.MentorEmployeeId).RequiredId();
        RuleFor(x => x.PlannedEndDate).GreaterThanOrEqualTo(x => x.StartDate).WithMessage(_ => Texts.T("Ngày dự kiến kết thúc không được trước ngày bắt đầu."));
    }
}

internal sealed class UpdateProbationValidator : AbstractValidator<UpdateProbationCommand>
{
    public UpdateProbationValidator()
    {
        RuleFor(x => x.MentorEmployeeId).RequiredId();
        RuleFor(x => x.Reason).MaximumLength(1000);
    }
}

internal sealed class ConcludeProbationValidator : AbstractValidator<ConcludeProbationCommand>
{
    public ConcludeProbationValidator() => RuleFor(x => x.DecisionId).RequiredId();
}

internal sealed class CancelProbationValidator : AbstractValidator<CancelProbationCommand>
{
    public CancelProbationValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class WaiveOnboardingTaskValidator : AbstractValidator<WaiveOnboardingTaskCommand>
{
    public WaiveOnboardingTaskValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

/// <summary>Phạm vi đọc thử việc: nhân viên xem được với HR.EmployeeProbation.Read, hoặc người gọi là người hướng dẫn.</summary>
internal sealed class ProbationReader(IHumanResourceDbContext db, PersonnelAccess access, PeopleDirectory people, IOptions<PersonnelOptions> options)
{
    public async Task<IQueryable<EmployeeProbation>> VisibleAsync(CancellationToken cancellationToken)
    {
        var employees = await access.EmployeeIdsAsync(HumanResourcePermissions.Probation.Read, cancellationToken);
        var me = access.Me;
        return db.EmployeeProbations.Where(p => employees.Contains(p.EmployeeId) || p.MentorUserId == me);
    }

    public async Task<IReadOnlyList<EmployeeProbationViewDto>> ViewsAsync(IReadOnlyList<EmployeeProbation> probations, CancellationToken cancellationToken)
    {
        if (probations.Count == 0) return [];
        var ids = probations.Select(p => p.Id).ToList();
        var employeeIds = probations.Select(p => p.EmployeeId).Distinct().ToList();
        var decisionIds = probations.Where(p => p.EmployeeDecisionId != null).Select(p => p.EmployeeDecisionId!.Value).ToList();
        var employees = await db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => (e.Code, e.Name), cancellationToken);
        var decisions = await db.EmployeeDecisions.AsNoTracking().Where(d => decisionIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => (d.Type, d.EffectiveDate), cancellationToken);
        var tasks = (await db.OnboardingTasks.AsNoTracking().Where(t => ids.Contains(t.EmployeeProbationId))
                .OrderBy(t => t.DueDate).ThenBy(t => t.CreatedAt).ToListAsync(cancellationToken))
            .ToLookup(t => t.EmployeeProbationId);
        var names = await people.PeopleAsync(probations.Select(p => p.MentorUserId).Concat(tasks.SelectMany(g => g).Select(t => t.OwnerUserId)),
            cancellationToken);
        var today = access.Today;
        return probations.Select(p =>
        {
            var (code, name) = employees.GetValueOrDefault(p.EmployeeId, ("", ""));
            string? outcome = null;
            DateOnly? effective = null;
            if (p.EmployeeDecisionId is { } decisionId && decisions.TryGetValue(decisionId, out var decision))
            {
                outcome = OutcomeOf(decision.Type);
                effective = decision.EffectiveDate;
            }
            var list = tasks[p.Id].Select(t => t.ToDto()).ToList();
            return new EmployeeProbationViewDto(p.ToDto(), code, name, outcome, effective, list,
                list.Count(t => t.Status == nameof(OnboardingTaskStatus.Open)), p.PlannedEndDate.DayNumber - today.DayNumber,
                names.Where(n => n.Key == p.MentorUserId || list.Any(t => t.OwnerUserId == n.Key)).ToDictionary(n => n.Key, n => n.Value.Name),
                names.TryGetValue(p.MentorUserId, out var mentor) ? mentor.EmployeeId : null);
        }).ToList();
    }

    public async Task<EmployeeProbationViewDto> ViewAsync(EmployeeProbation probation, CancellationToken cancellationToken) =>
        (await ViewsAsync([probation], cancellationToken))[0];

    /// <summary>Loại quyết định → kết luận: Confirmation = đạt, Termination = không đạt, khác = không dùng được.</summary>
    public string? OutcomeOf(string decisionType) => options.Value.Decision(decisionType) switch
    {
        { Confirmation: true } => nameof(EmployeeProbationStatus.Passed),
        { Termination: true } => nameof(EmployeeProbationStatus.Failed),
        _ => null,
    };
}
