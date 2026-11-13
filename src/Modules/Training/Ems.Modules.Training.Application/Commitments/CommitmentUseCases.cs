using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Training.Contracts;
using Ems.Modules.Training.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Training.Application.Commitments;

// FR-TRN-006, UAT-092 – chốt 2026-11-13: cam kết theo ghi danh đã duyệt; số tiền do nhân sự nhập (gợi ý chi phí thực tế ÷ số học viên tham gia);
// nghỉ việc trước hạn (quyết định nghỉ việc đã duyệt) → Worker lập khoản hoàn trả nháp theo tỷ lệ thời gian còn lại; nhân sự điều chỉnh/miễn rồi trình SYS;
// duyệt xong mới là khoản phải thu, nhân sự ghi nhận đã thu (ngày + chứng từ DOC). Chưa lập công nợ FIN (FIN cần đối tác).

[RequirePermission(TrainingPermissions.CommitmentRead)]
public sealed record ListTrainingCommitmentsQuery(TrainingCommitmentStatus? Status, Guid? TrainingCourseId, Guid? EmployeeId)
    : IQuery<IReadOnlyList<TrainingCommitmentViewDto>>;

[RequirePermission(TrainingPermissions.CommitmentRead)]
public sealed record GetTrainingCommitmentQuery(Guid Id) : IQuery<TrainingCommitmentViewDto>;

/// <summary>Gợi ý số tiền và ngày bắt đầu cho ghi danh – không tự áp.</summary>
[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record GetTrainingCommitmentSuggestionQuery(Guid TrainingEnrollmentId) : IQuery<TrainingCommitmentSuggestionDto>;

[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record CreateTrainingCommitmentCommand(Guid TrainingEnrollmentId, int ServiceMonths, decimal Amount, string CurrencyCode, DateOnly StartDate,
    Guid? SignedDocumentId) : ICommand<TrainingCommitmentViewDto>;

[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record UpdateTrainingCommitmentCommand(Guid Id, byte[] RowVersion, int ServiceMonths, decimal Amount, string CurrencyCode, DateOnly StartDate,
    Guid? SignedDocumentId) : ICommand<TrainingCommitmentViewDto>;

/// <summary>Hiệu lực: cần văn bản cam kết đã ký.</summary>
[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record ActivateTrainingCommitmentCommand(Guid Id, byte[] RowVersion) : ICommand<TrainingCommitmentViewDto>;

/// <summary>Miễn cam kết có lý do. Cam kết đã vi phạm: khoản hoàn trả còn nháp được hủy cùng lý do; đã trình/duyệt thì không miễn.</summary>
[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record WaiveTrainingCommitmentCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<TrainingCommitmentViewDto>;

[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record AdjustTrainingRepaymentCommand(Guid Id, byte[] RowVersion, decimal Amount, string? Note) : ICommand<TrainingRepaymentDto>;

[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record SubmitTrainingRepaymentCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>Hủy khoản hoàn trả nháp (miễn) có lý do → cam kết chuyển Waived.</summary>
[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record CancelTrainingRepaymentCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<TrainingRepaymentDto>;

[RequirePermission(TrainingPermissions.CommitmentManage)]
public sealed record CollectTrainingRepaymentCommand(Guid Id, byte[] RowVersion, DateOnly CollectedOn, Guid EvidenceDocumentId) : ICommand<TrainingRepaymentDto>;

internal sealed class CreateCommitmentValidator : AbstractValidator<CreateTrainingCommitmentCommand>
{
    public CreateCommitmentValidator()
    {
        RuleFor(x => x.TrainingEnrollmentId).NotEmpty();
        RuleFor(x => x.CurrencyCode).RequiredText(3);
    }
}

internal sealed class UpdateCommitmentValidator : AbstractValidator<UpdateTrainingCommitmentCommand>
{
    public UpdateCommitmentValidator() => RuleFor(x => x.CurrencyCode).RequiredText(3);
}

internal sealed class WaiveCommitmentValidator : AbstractValidator<WaiveTrainingCommitmentCommand>
{
    public WaiveCommitmentValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class AdjustRepaymentValidator : AbstractValidator<AdjustTrainingRepaymentCommand>
{
    public AdjustRepaymentValidator() => RuleFor(x => x.Note).MaximumLength(1000);
}

internal sealed class CancelRepaymentValidator : AbstractValidator<CancelTrainingRepaymentCommand>
{
    public CancelRepaymentValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class CollectRepaymentValidator : AbstractValidator<CollectTrainingRepaymentCommand>
{
    public CollectRepaymentValidator() => RuleFor(x => x.EvidenceDocumentId).NotEmpty();
}

/// <summary>Bản xem cam kết: nhân viên (mã – tên), khóa học, khoản hoàn trả.</summary>
internal sealed class CommitmentViews(ITrainingDbContext db, IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    public const string CommitmentType = "Training_Commitment";

    public async Task<TrainingCommitmentViewDto> OneAsync(TrainingCommitment commitment, CancellationToken cancellationToken) =>
        (await ManyAsync([commitment], cancellationToken))[0];

    public async Task<IReadOnlyList<TrainingCommitmentViewDto>> ManyAsync(IReadOnlyList<TrainingCommitment> commitments, CancellationToken cancellationToken)
    {
        if (commitments.Count == 0) return [];
        var enrollmentIds = commitments.Select(c => c.TrainingEnrollmentId).Distinct().ToList();
        var enrollments = await (from e in db.TrainingEnrollments.AsNoTracking()
                                 join c in db.TrainingCourses.AsNoTracking() on e.TrainingCourseId equals c.Id
                                 where enrollmentIds.Contains(e.Id)
                                 select new { e.Id, e.EmployeeId, CourseId = c.Id, c.Code, c.Name }).ToDictionaryAsync(x => x.Id, cancellationToken);
        var ids = commitments.Select(c => c.Id).ToList();
        var repayments = await db.TrainingRepayments.AsNoTracking().Where(r => ids.Contains(r.TrainingCommitmentId))
            .Select(TrainingRepaymentMappings.Projection).ToDictionaryAsync(r => r.TrainingCommitmentId, cancellationToken);
        var contacts = (await humanResource.GetEmployeeContactsAsync(enrollments.Values.Select(e => e.EmployeeId).Distinct().ToList(), clock.GetLocalToday(),
            cancellationToken)).ToDictionary(c => c.EmployeeId);
        return commitments.Select(c =>
        {
            var e = enrollments[c.TrainingEnrollmentId];
            var person = contacts.GetValueOrDefault(e.EmployeeId);
            return new TrainingCommitmentViewDto(c.ToDto(), e.EmployeeId, person?.Code ?? "", person?.Name ?? "", e.CourseId, e.Code, e.Name,
                repayments.GetValueOrDefault(c.Id));
        }).ToList();
    }
}

internal sealed class CommitmentHandlers(
    ITrainingDbContext db,
    CommitmentViews views,
    IDocumentsModuleApi documents,
    IWorkflowModuleApi workflow,
    ICurrentUser currentUser,
    TimeProvider clock) :
    IQueryHandler<ListTrainingCommitmentsQuery, IReadOnlyList<TrainingCommitmentViewDto>>,
    IQueryHandler<GetTrainingCommitmentQuery, TrainingCommitmentViewDto>,
    IQueryHandler<GetTrainingCommitmentSuggestionQuery, TrainingCommitmentSuggestionDto>,
    ICommandHandler<CreateTrainingCommitmentCommand, TrainingCommitmentViewDto>,
    ICommandHandler<UpdateTrainingCommitmentCommand, TrainingCommitmentViewDto>,
    ICommandHandler<ActivateTrainingCommitmentCommand, TrainingCommitmentViewDto>,
    ICommandHandler<WaiveTrainingCommitmentCommand, TrainingCommitmentViewDto>,
    ICommandHandler<AdjustTrainingRepaymentCommand, TrainingRepaymentDto>,
    ICommandHandler<SubmitTrainingRepaymentCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelTrainingRepaymentCommand, TrainingRepaymentDto>,
    ICommandHandler<CollectTrainingRepaymentCommand, TrainingRepaymentDto>
{
    public async Task<Result<IReadOnlyList<TrainingCommitmentViewDto>>> Handle(ListTrainingCommitmentsQuery query, CancellationToken cancellationToken)
    {
        var rows = await (from c in db.TrainingCommitments.AsNoTracking()
                          join e in db.TrainingEnrollments.AsNoTracking() on c.TrainingEnrollmentId equals e.Id
                          where (query.Status == null || c.Status == query.Status)
                                && (query.TrainingCourseId == null || e.TrainingCourseId == query.TrainingCourseId)
                                && (query.EmployeeId == null || e.EmployeeId == query.EmployeeId)
                          orderby c.CreatedAt descending
                          select c).ToListAsync(cancellationToken);
        return Result.Success(await views.ManyAsync(rows, cancellationToken));
    }

    public async Task<Result<TrainingCommitmentViewDto>> Handle(GetTrainingCommitmentQuery query, CancellationToken cancellationToken)
    {
        var commitment = await db.TrainingCommitments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
        return commitment is null ? CommonErrors.NotFound(nameof(TrainingCommitment)) : await views.OneAsync(commitment, cancellationToken);
    }

    public async Task<Result<TrainingCommitmentSuggestionDto>> Handle(GetTrainingCommitmentSuggestionQuery query, CancellationToken cancellationToken)
    {
        var enrollment = await db.TrainingEnrollments.AsNoTracking().FirstOrDefaultAsync(e => e.Id == query.TrainingEnrollmentId, cancellationToken);
        if (enrollment is null) return CommonErrors.NotFound(nameof(TrainingEnrollment));
        var course = await db.TrainingCourses.AsNoTracking().FirstAsync(c => c.Id == enrollment.TrainingCourseId, cancellationToken);
        var detail = await db.TrainingCourseDetails.AsNoTracking().FirstAsync(d => d.TrainingCourseId == course.Id, cancellationToken);
        var attendees = await (from e in db.TrainingEnrollments
                               join s in db.TrainingEnrollmentStates on e.Id equals s.TrainingEnrollmentId
                               where e.TrainingCourseId == course.Id && s.Status == TrainingEnrollmentStateStatus.Approved
                                     && (e.AttendanceResult == "Attended" || e.AttendanceResult == "Partial")
                               select e.Id).CountAsync(cancellationToken);
        decimal? suggested = detail.ActualCost is { } cost && attendees > 0 ? Math.Round(cost / attendees, 2, MidpointRounding.AwayFromZero) : null;
        return new TrainingCommitmentSuggestionDto(enrollment.Id, detail.ActualCost, detail.CurrencyCode, attendees, suggested, EmsTime.ToLocalDate(course.EndAt));
    }

    public async Task<Result<TrainingCommitmentViewDto>> Handle(CreateTrainingCommitmentCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await db.TrainingEnrollments.AsNoTracking().FirstOrDefaultAsync(e => e.Id == command.TrainingEnrollmentId, cancellationToken);
        if (enrollment is null) return CommonErrors.ReferenceNotFound(nameof(TrainingEnrollment), "trainingEnrollmentId");
        var state = await db.TrainingEnrollmentStates.AsNoTracking().FirstAsync(s => s.TrainingEnrollmentId == enrollment.Id, cancellationToken);
        if (state.Status != TrainingEnrollmentStateStatus.Approved) return CommitmentErrors.EnrollmentNotApproved;
        if (await db.TrainingCommitments.AnyAsync(c => c.TrainingEnrollmentId == enrollment.Id, cancellationToken)) return CommitmentErrors.Exists;
        var document = await CheckDocumentAsync(command.SignedDocumentId, "signedDocumentId", cancellationToken);
        if (document.IsFailure) return document.Error;
        var commitment = TrainingCommitment.Create(currentUser.CompanyId, enrollment.Id, command.ServiceMonths, command.Amount, command.CurrencyCode,
            command.StartDate, command.SignedDocumentId);
        db.TrainingCommitments.Add(commitment);
        await db.SaveChangesAsync(cancellationToken);
        return await views.OneAsync(commitment, cancellationToken);
    }

    public async Task<Result<TrainingCommitmentViewDto>> Handle(UpdateTrainingCommitmentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCommitmentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var document = await CheckDocumentAsync(command.SignedDocumentId, "signedDocumentId", cancellationToken);
        if (document.IsFailure) return document.Error;
        loaded.Value.Set(command.ServiceMonths, command.Amount, command.CurrencyCode, command.StartDate, command.SignedDocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return await views.OneAsync(loaded.Value, cancellationToken);
    }

    public async Task<Result<TrainingCommitmentViewDto>> Handle(ActivateTrainingCommitmentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCommitmentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var commitment = loaded.Value;
        if (!commitment.IsDraft) return CommitmentErrors.Locked;
        var document = await CheckDocumentAsync(commitment.SignedDocumentId, "signedDocumentId", cancellationToken);
        if (document.IsFailure) return document.Error;
        commitment.Activate();
        await db.SaveChangesAsync(cancellationToken);
        return await views.OneAsync(commitment, cancellationToken);
    }

    public async Task<Result<TrainingCommitmentViewDto>> Handle(WaiveTrainingCommitmentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCommitmentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var commitment = loaded.Value;
        var reason = command.Reason.Trim();
        if (commitment.Status == TrainingCommitmentStatus.Breached)
        {
            var repayment = await db.TrainingRepayments.FirstOrDefaultAsync(r => r.TrainingCommitmentId == commitment.Id, cancellationToken);
            if (repayment is { IsDraft: false }) return CommitmentErrors.RepaymentLocked;
            repayment?.Cancel(reason);
        }
        commitment.Waive();
        db.RecordAccess(CommitmentViews.CommitmentType, commitment.Id, "Waive", new { reason });
        await db.SaveChangesAsync(cancellationToken);
        return await views.OneAsync(commitment, cancellationToken);
    }

    public async Task<Result<TrainingRepaymentDto>> Handle(AdjustTrainingRepaymentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadRepaymentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var repayment = loaded.Value;
        var before = repayment.Amount;
        repayment.Adjust(command.Amount, command.Note);
        if (before != repayment.Amount)
            db.RecordAccess(RepaymentWorkflow.Type, repayment.Id, "Adjust", new { calculated = repayment.CalculatedAmount, from = before, to = repayment.Amount });
        await db.SaveChangesAsync(cancellationToken);
        return repayment.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitTrainingRepaymentCommand command, CancellationToken cancellationToken)
    {
        var repayment = await db.TrainingRepayments.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (repayment is null) return CommonErrors.NotFound(nameof(TrainingRepayment));
        if (!repayment.IsDraft) return CommitmentErrors.RepaymentLocked;
        repayment.Submit();
        await db.SaveChangesAsync(cancellationToken);
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(RepaymentWorkflow.Type, repayment.Id, cancellationToken);
        }
        catch
        {
            repayment.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        if (submitted.IsFailure)
        {
            repayment.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return submitted;
    }

    public async Task<Result<TrainingRepaymentDto>> Handle(CancelTrainingRepaymentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadRepaymentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var repayment = loaded.Value;
        if (!repayment.IsDraft) return CommitmentErrors.RepaymentLocked;
        var commitment = await db.TrainingCommitments.FirstAsync(c => c.Id == repayment.TrainingCommitmentId, cancellationToken);
        var reason = command.Reason.Trim();
        repayment.Cancel(reason);
        commitment.Waive();
        db.RecordAccess(CommitmentViews.CommitmentType, commitment.Id, "Waive", new { reason, repaymentId = repayment.Id });
        await db.SaveChangesAsync(cancellationToken);
        return repayment.ToDto();
    }

    public async Task<Result<TrainingRepaymentDto>> Handle(CollectTrainingRepaymentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadRepaymentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var repayment = loaded.Value;
        if (repayment.Status != TrainingRepaymentStatus.Approved) return CommitmentErrors.RepaymentLocked;
        if (command.CollectedOn > clock.GetLocalToday()) return Error.Validation("collectedOn", "Ngày thu không được sau hôm nay.");
        var document = await CheckDocumentAsync(command.EvidenceDocumentId, "evidenceDocumentId", cancellationToken);
        if (document.IsFailure) return document.Error;
        repayment.Collect(command.CollectedOn, command.EvidenceDocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return repayment.ToDto();
    }

    private async Task<Result> CheckDocumentAsync(Guid? documentId, string field, CancellationToken cancellationToken)
    {
        if (documentId is not { } id) return Result.Success();
        return await documents.DocumentExistsAsync(id, cancellationToken) ? Result.Success() : CommonErrors.ReferenceNotFound("Document", field);
    }

    private async Task<Result<TrainingCommitment>> LoadCommitmentAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var commitment = await db.TrainingCommitments.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (commitment is null) return CommonErrors.NotFound(nameof(TrainingCommitment));
        var version = db.CheckAndTrackVersion(commitment, rowVersion);
        return version.IsFailure ? version.Error : commitment;
    }

    private async Task<Result<TrainingRepayment>> LoadRepaymentAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var repayment = await db.TrainingRepayments.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (repayment is null) return CommonErrors.NotFound(nameof(TrainingRepayment));
        var version = db.CheckAndTrackVersion(repayment, rowVersion);
        return version.IsFailure ? version.Error : repayment;
    }
}

/// <summary>
/// Khoản hoàn trả là hồ sơ nguồn SYS (Resource_Type "Training_Repayment"): duyệt (đúng phiên bản) → Approved = khoản phải thu; khác → về nháp.
/// Phiên bản = mã băm số tiền/ngày căn cứ/ghi chú (BR-WF-01); người lập = người trình; hạn mức = số tiền hoàn trả.
/// </summary>
internal sealed class RepaymentWorkflow(ITrainingDbContext db, ILogger<RepaymentWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Training_Repayment";

    public string ResourceType => Type;

    private static string VersionOf(TrainingRepayment r) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", r.Id, r.TrainingCommitmentId, r.BasisDate.DayNumber,
            r.CalculatedAmount, r.Amount, r.CurrencyCode, r.Note))));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var repayment = await db.TrainingRepayments.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (repayment is null) return CommonErrors.NotFound(nameof(TrainingRepayment));
        if (repayment.Status != TrainingRepaymentStatus.Pending_Approval) return CommitmentErrors.RepaymentLocked;
        return new WorkflowResourceSnapshot(VersionOf(repayment), repayment.UpdatedByUserId ?? repayment.CreatedByUserId, repayment.Amount);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var repayment = await db.TrainingRepayments.FirstOrDefaultAsync(r => r.Id == completion.ResourceId, cancellationToken);
        if (repayment is null || repayment.Status != TrainingRepaymentStatus.Pending_Approval) return;
        if (completion.Outcome == WorkflowOutcome.Approved && VersionOf(repayment) == completion.ResourceVersion) repayment.Approve();
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Khoản hoàn trả {RepaymentId} đổi sau khi trình (quy trình {InstanceId}).", repayment.Id, completion.InstanceId);
            repayment.ReturnToDraft();
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Tác vụ Worker (FR-TRN-006): cam kết đang hiệu lực mà nhân viên có quyết định nghỉ việc đã duyệt, hiệu lực trước ngày kết thúc cam kết và đã tới ngày
/// → Breached + khoản hoàn trả nháp theo tỷ lệ thời gian còn lại tại ngày nghỉ; hết hạn cam kết → Fulfilled. Idempotent: chỉ xét cam kết Active,
/// mỗi cam kết tối đa một khoản hoàn trả (khóa duy nhất).
/// </summary>
public sealed class CommitmentLifecycleService(ITrainingDbContext db, IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var active = await (from c in db.TrainingCommitments
                            join e in db.TrainingEnrollments on c.TrainingEnrollmentId equals e.Id
                            where c.Status == TrainingCommitmentStatus.Active
                            select new { Commitment = c, e.EmployeeId }).ToListAsync(cancellationToken);
        if (active.Count == 0) return 0;
        var terminations = await humanResource.GetTerminationsAsync(active.Select(x => x.EmployeeId).Distinct().ToList(), cancellationToken);
        var changed = 0;
        foreach (var x in active)
        {
            var c = x.Commitment;
            if (terminations.TryGetValue(x.EmployeeId, out var t) && t.EffectiveDate <= today && t.EffectiveDate < c.EndDate)
            {
                c.Breach();
                db.TrainingRepayments.Add(TrainingRepayment.Create(c.CompanyId, c.Id, t.EffectiveDate, c.RepaymentOn(t.EffectiveDate), c.CurrencyCode));
                db.RecordAccess(CommitmentViews.CommitmentType, c.Id, "Breach", new { decisionId = t.DecisionId, number = t.Number, effectiveDate = t.EffectiveDate });
            }
            else if (c.EndDate <= today) c.Fulfil();
            else continue;
            changed++;
        }
        if (changed > 0) await db.SaveChangesAsync(cancellationToken);
        return changed;
    }
}

/// <summary>Chu kỳ tác vụ cam kết (Worker).</summary>
public sealed class CommitmentLifecycleOptions
{
    public const string SectionName = "Training:CommitmentLifecycle";

    public bool Enabled { get; set; } = true;

    public int IntervalMinutes { get; set; } = 60;
}
