using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.HumanResource.Application.Personnel;

internal sealed class ProbationHandlers(IHumanResourceDbContext db, PersonnelAccess access, ProbationReader reader, PeopleDirectory people,
    IOptions<PersonnelOptions> options, ISecurityModuleApi security) :
    IQueryHandler<ListProbationsQuery, IReadOnlyList<EmployeeProbationViewDto>>,
    IQueryHandler<GetProbationQuery, EmployeeProbationViewDto>,
    ICommandHandler<OpenProbationCommand, EmployeeProbationViewDto>,
    ICommandHandler<UpdateProbationCommand, EmployeeProbationViewDto>,
    ICommandHandler<ConcludeProbationCommand, ProbationConclusionDto>,
    ICommandHandler<CancelProbationCommand, EmployeeProbationViewDto>,
    ICommandHandler<CompleteOnboardingTaskCommand, OnboardingTaskDto>,
    ICommandHandler<WaiveOnboardingTaskCommand, OnboardingTaskDto>
{
    private const string Resource = "Employee_Probation";

    public async Task<Result<IReadOnlyList<EmployeeProbationViewDto>>> Handle(ListProbationsQuery query, CancellationToken cancellationToken)
    {
        var items = await reader.VisibleAsync(cancellationToken);
        if (query.Status is { } status) items = items.Where(p => p.Status == status);
        if (query.EmployeeId is { } employeeId) items = items.Where(p => p.EmployeeId == employeeId);
        if (query.Mine) items = items.Where(p => p.MentorUserId == access.Me);
        if (query.EndingWithinDays is { } days)
        {
            var horizon = access.Today.AddDays(Math.Max(0, days));
            items = items.Where(p => p.Status == EmployeeProbationStatus.Ongoing && p.PlannedEndDate <= horizon);
        }
        var list = await items.AsNoTracking().OrderBy(p => p.PlannedEndDate).ThenBy(p => p.CreatedAt).Take(500).ToListAsync(cancellationToken);
        return Result.Success(await reader.ViewsAsync(list, cancellationToken));
    }

    public async Task<Result<EmployeeProbationViewDto>> Handle(GetProbationQuery query, CancellationToken cancellationToken)
    {
        var probation = await (await reader.VisibleAsync(cancellationToken)).AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.Id, cancellationToken);
        return probation is null ? CommonErrors.NotFound(nameof(EmployeeProbation)) : await reader.ViewAsync(probation, cancellationToken);
    }

    public async Task<Result<EmployeeProbationViewDto>> Handle(OpenProbationCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Probation.Manage, command.EmployeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == command.EmployeeId, cancellationToken);
        if (employee.Status == EmployeeStatus.Inactive) return ProbationErrors.EmployeeInactive;
        if (await db.EmployeeProbations.AnyAsync(p => p.EmployeeId == command.EmployeeId && p.Status == EmployeeProbationStatus.Ongoing, cancellationToken))
            return ProbationErrors.AlreadyOngoing;
        var mentor = await MentorAsync(command.EmployeeId, command.MentorEmployeeId, cancellationToken);
        if (mentor.IsFailure) return mentor.Error;

        var probation = EmployeeProbation.Create(access.CompanyId, command.EmployeeId, mentor.Value, command.StartDate, command.PlannedEndDate);
        db.EmployeeProbations.Add(probation);
        foreach (var template in options.Value.OnboardingTasks)
        {
            // Người phụ trách: người đầu tiên đang hoạt động trong vai trò mẫu; không có vai trò/người → người hướng dẫn.
            var owner = template.OwnerRoleCode is { Length: > 0 } role
                ? (await security.GetActiveUserIdsInRoleAsync(role, access.Now, cancellationToken)).Order().FirstOrDefault()
                : Guid.Empty;
            if (owner == Guid.Empty) owner = mentor.Value;
            db.OnboardingTasks.Add(OnboardingTask.Create(access.CompanyId, probation.Id, owner, template.Type,
                command.StartDate.AddDays(template.DueDaysAfterStart)));
        }
        await db.SaveChangesAsync(cancellationToken);
        return await reader.ViewAsync(probation, cancellationToken);
    }

    public async Task<Result<EmployeeProbationViewDto>> Handle(UpdateProbationCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var probation = loaded.Value;
        var reason = command.Reason?.Trim();
        var extended = command.PlannedEndDate != probation.PlannedEndDate;
        if (extended && string.IsNullOrEmpty(reason)) return ProbationErrors.ExtensionReasonRequired;
        var mentor = await MentorAsync(probation.EmployeeId, command.MentorEmployeeId, cancellationToken);
        if (mentor.IsFailure) return mentor.Error;
        var previousEnd = probation.PlannedEndDate;
        probation.Set(mentor.Value, command.PlannedEndDate);
        if (extended) db.RecordAccess(Resource, probation.Id, "Extend", new { from = previousEnd, to = command.PlannedEndDate, reason });
        await db.SaveChangesAsync(cancellationToken);
        return await reader.ViewAsync(probation, cancellationToken);
    }

    public async Task<Result<ProbationConclusionDto>> Handle(ConcludeProbationCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var probation = loaded.Value;

        // UAT-017: chỉ quyết định ĐÃ DUYỆT của chính nhân viên, loại chuyển chính thức (đạt) hoặc nghỉ việc (không đạt).
        var decision = await db.EmployeeDecisions.AsNoTracking().FirstOrDefaultAsync(d => d.Id == command.DecisionId, cancellationToken);
        var outcome = decision is null ? null : reader.OutcomeOf(decision.Type);
        if (decision is null || decision.EmployeeId != probation.EmployeeId || decision.Status != EmployeeDecisionStatus.Approved || outcome is null)
            return ProbationErrors.DecisionInvalid;
        if (await db.EmployeeProbations.AnyAsync(p => p.EmployeeDecisionId == decision.Id && p.Id != probation.Id, cancellationToken))
            return ProbationErrors.DecisionUsed;

        // Đạt cần đánh giá thử việc đã duyệt (chốt 2026-11-13); không đạt thì đánh giá là tùy chọn nhưng nếu có phải hợp lệ.
        if (command.EvaluationId is { } evaluationId)
        {
            var valid = await db.EmployeeEvaluations.AnyAsync(e => e.Id == evaluationId && e.EmployeeId == probation.EmployeeId
                                                                   && e.Status == EmployeeEvaluationStatus.Approved, cancellationToken);
            if (!valid) return ProbationErrors.EvaluationRequired;
        }
        else if (outcome == nameof(EmployeeProbationStatus.Passed)) return ProbationErrors.EvaluationRequired;

        probation.Conclude(decision.Id, command.EvaluationId);
        db.RecordAccess(Resource, probation.Id, "Conclude", new { outcome, decision = decision.Number, decision.EffectiveDate });
        if (decision.EffectiveDate <= access.Today) ProbationLifecycle.Apply(probation, outcome);
        await db.SaveChangesAsync(cancellationToken);

        var view = await reader.ViewAsync(probation, cancellationToken);
        var warnings = view.Tasks.Where(t => t.Status == nameof(OnboardingTaskStatus.Open))
            .Select(t => Texts.F("Việc tiếp nhận '{0}' chưa hoàn thành.", t.Type)).ToList();
        return new ProbationConclusionDto(view, warnings);
    }

    public async Task<Result<EmployeeProbationViewDto>> Handle(CancelProbationCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var probation = loaded.Value;
        probation.Cancel();
        db.RecordAccess(Resource, probation.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await reader.ViewAsync(probation, cancellationToken);
    }

    public async Task<Result<OnboardingTaskDto>> Handle(CompleteOnboardingTaskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadTaskAsync(command.Id, command.RowVersion, manageOnly: false, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        if (!await access.DocumentExistsAsync(command.EvidenceDocumentId, cancellationToken)) return PersonnelErrors.EvidenceRequired;
        loaded.Value.Complete(command.EvidenceDocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.ToDto();
    }

    public async Task<Result<OnboardingTaskDto>> Handle(WaiveOnboardingTaskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadTaskAsync(command.Id, command.RowVersion, manageOnly: true, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Waive();
        db.RecordAccess("Onboarding_Task", loaded.Value.Id, "Waive", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.ToDto();
    }

    /// <summary>Người hướng dẫn chọn theo nhân viên (chốt 2026-11-13): khác nhân viên thử việc, có tài khoản đang hoạt động.</summary>
    private async Task<Result<Guid>> MentorAsync(Guid employeeId, Guid mentorEmployeeId, CancellationToken cancellationToken) =>
        mentorEmployeeId == employeeId
            ? ProbationErrors.MentorIsEmployee
            : await people.UserOfAsync(mentorEmployeeId, "mentorEmployeeId", cancellationToken);

    private async Task<Result<EmployeeProbation>> LoadAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var probation = await db.EmployeeProbations.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (probation is null || !await access.CanSeeEmployeeAsync(HumanResourcePermissions.Probation.Manage, probation.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(EmployeeProbation));
        var version = db.CheckAndTrackVersion(probation, rowVersion);
        if (version.IsFailure) return version.Error;
        return probation.IsOngoing && !probation.IsConcluded ? probation : ProbationErrors.Locked;
    }

    private async Task<Result<OnboardingTask>> LoadTaskAsync(Guid id, byte[] rowVersion, bool manageOnly, CancellationToken cancellationToken)
    {
        var task = await db.OnboardingTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        var employeeId = task is null ? (Guid?)null
            : await db.EmployeeProbations.Where(p => p.Id == task.EmployeeProbationId).Select(p => (Guid?)p.EmployeeId).FirstOrDefaultAsync(cancellationToken);
        if (task is null || employeeId is null) return CommonErrors.NotFound(nameof(OnboardingTask));
        var manager = await access.CanSeeEmployeeAsync(HumanResourcePermissions.Probation.Manage, employeeId.Value, cancellationToken);
        if (!manager && (manageOnly || task.OwnerUserId != access.Me))
            return task.OwnerUserId == access.Me || await access.CanSeeEmployeeAsync(HumanResourcePermissions.Probation.Read, employeeId.Value, cancellationToken)
                ? ProbationErrors.NotTaskOwner
                : CommonErrors.NotFound(nameof(OnboardingTask));
        var version = db.CheckAndTrackVersion(task, rowVersion);
        if (version.IsFailure) return version.Error;
        return task.IsOpen ? task : ProbationErrors.TaskNotOpen;
    }
}

internal static class ProbationLifecycle
{
    public static void Apply(EmployeeProbation probation, string outcome)
    {
        if (outcome == nameof(EmployeeProbationStatus.Passed)) probation.Pass();
        else probation.Fail();
    }
}

/// <summary>
/// Worker (chốt 2026-11-13): tới ngày hiệu lực của quyết định kết luận → Passed/Failed; nhắc người hướng dẫn + vai trò nhân sự trước ngày dự kiến
/// kết thúc theo mốc (chống trùng theo đợt + ngày kết thúc + mốc, nên gia hạn sẽ nhắc lại). Idempotent.
/// </summary>
public sealed class ProbationService(IHumanResourceDbContext db, IOptions<PersonnelOptions> options, IOptions<ProbationReminderOptions> reminders,
    ISecurityModuleApi security, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<int> ApplyConclusionsAsync(CancellationToken cancellationToken)
    {
        var today = Ems.SharedKernel.Time.EmsTime.ToLocalDate(clock.GetUtcNow());
        var due = await (from p in db.EmployeeProbations
                         join d in db.EmployeeDecisions on p.EmployeeDecisionId equals d.Id
                         where p.Status == EmployeeProbationStatus.Ongoing && d.Status == EmployeeDecisionStatus.Approved && d.EffectiveDate <= today
                         select new { Probation = p, d.Type }).ToListAsync(cancellationToken);
        var changed = 0;
        foreach (var item in due)
        {
            var type = options.Value.Decision(item.Type);
            var outcome = type?.Confirmation == true ? nameof(EmployeeProbationStatus.Passed)
                : type?.Termination == true ? nameof(EmployeeProbationStatus.Failed) : null;
            if (outcome is null) continue;   // cấu hình loại quyết định đã đổi – để nhân sự xử lý
            ProbationLifecycle.Apply(item.Probation, outcome);
            changed++;
        }
        if (changed > 0) await db.SaveChangesAsync(cancellationToken);
        return changed;
    }

    public async Task<int> RemindAsync(CancellationToken cancellationToken)
    {
        var settings = reminders.Value;
        var days = settings.EffectiveDays;
        if (!settings.Enabled || days.Count == 0) return 0;
        var today = Ems.SharedKernel.Time.EmsTime.ToLocalDate(clock.GetUtcNow());
        var horizon = today.AddDays(days.Max());
        var ending = await db.EmployeeProbations.AsNoTracking()
            .Where(p => p.Status == EmployeeProbationStatus.Ongoing && p.EmployeeDecisionId == null && p.PlannedEndDate >= today && p.PlannedEndDate <= horizon)
            .ToListAsync(cancellationToken);
        if (ending.Count == 0) return 0;
        var hr = await security.GetActiveUserIdsInRoleAsync(settings.RecipientRoleCode, clock.GetUtcNow(), cancellationToken);
        var employeeIds = ending.Select(p => p.EmployeeId).Distinct().ToList();
        var names = await db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => $"{e.Code} – {e.Name}", cancellationToken);
        var created = 0;
        foreach (var probation in ending)
        {
            var left = probation.PlannedEndDate.DayNumber - today.DayNumber;
            var milestone = days.Where(d => left <= d).DefaultIfEmpty(-1).Min();
            if (milestone < 0) continue;
            var recipients = hr.Append(probation.MentorUserId).Distinct().ToList();
            created += await notifications.PublishAsync(NotificationRequest.Localized(recipients, "Employee_Probation", probation.Id,
                () => Texts.F("Thử việc của {0} kết thúc ngày {1:dd/MM/yyyy} (còn {2} ngày) – hoàn tất đánh giá và quyết định.",
                    names.GetValueOrDefault(probation.EmployeeId) ?? Texts.T("nhân viên"), probation.PlannedEndDate, left),
                $"HR-PROBATION:{probation.Id:N}:{probation.PlannedEndDate:yyyyMMdd}:{milestone}"), cancellationToken);
        }
        return created;
    }
}
