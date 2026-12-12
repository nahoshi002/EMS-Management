using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Risks.Application.Actions;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Risks.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Risks.Application.Registers;

// FR-RSK-001..003 (UAT-101..103), AC15, CL10, API-RSK-01..05 – chốt 2026-11-12.

[RequirePermission(RiskPermissions.RiskRead)]
/// <summary>Search: theo mã hoặc tên rủi ro (ô tìm kiếm danh sách và ô chọn hồ sơ liên kết).</summary>
public sealed record ListRisksQuery(PageRequest Page, RiskStatus? Status, Guid? OwnerUserId, bool ReviewDue, string? Search = null) : IQuery<PagedResult<RiskDto>>;

[RequirePermission(RiskPermissions.RiskRead)]
public sealed record GetRiskQuery(Guid Id) : IQuery<RiskDetailDto>;

[RequirePermission(RiskPermissions.RiskManage)]
public sealed record CreateRiskCommand(string Code, string Name, Guid OwnerUserId, string Context, string Cause, string Consequence) : ICommand<RiskDetailDto>;

[RequirePermission(RiskPermissions.RiskManage)]
public sealed record UpdateRiskCommand(Guid Id, byte[] RowVersion, string Name, Guid OwnerUserId, string Context, string Cause, string Consequence)
    : ICommand<RiskDetailDto>;

/// <summary>FR-RSK-002: đánh giá theo phiên bản tiêu chí hiện hành (bảng chỉ thêm).</summary>
[RequirePermission(RiskPermissions.RiskManage)]
public sealed record AssessRiskCommand(Guid Id, byte[] RowVersion, int Likelihood, int Impact) : ICommand<RiskDetailDto>;

/// <summary>API-RSK-05, FR-RSK-003: trình quyết định chấp nhận hoặc xử lý (kèm hành động nháp) qua SYS (202) – If-Match (quy tắc 9, B6).</summary>
[RequirePermission(RiskPermissions.RiskSubmit)]
public sealed record SubmitRiskDecisionCommand(Guid Id, byte[] RowVersion, string Decision, string? Note, DateOnly? NextReviewDate)
    : ICommand<WorkflowInstanceDto>;

/// <summary>AC15: đánh giá rủi ro còn lại và lịch theo dõi sau khi hành động đạt hiệu quả.</summary>
[RequirePermission(RiskPermissions.RiskManage)]
public sealed record FollowUpRiskCommand(Guid Id, byte[] RowVersion, string? Note, DateOnly NextReviewDate) : ICommand<RiskDetailDto>;

[RequirePermission(RiskPermissions.RiskManage)]
public sealed record CloseRiskCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<RiskDetailDto>;

[RequirePermission(RiskPermissions.RiskManage)]
public sealed record AddRiskLinkCommand(Guid RiskId, string SourceType, Guid SourceId) : ICommand<RiskDetailDto>;

[RequirePermission(RiskPermissions.RiskManage)]
public sealed record RemoveRiskLinkCommand(Guid Id) : ICommand<RiskDetailDto>;

/// <summary>NV-07, FR-RSK-004: liên kết nhiều–nhiều với sự cố.</summary>
[RequirePermission(RiskPermissions.RiskManage)]
public sealed record LinkRiskIncidentCommand(Guid RiskId, Guid IncidentId) : ICommand<RiskDetailDto>;

[RequirePermission(RiskPermissions.RiskManage)]
public sealed record UnlinkRiskIncidentCommand(Guid Id) : ICommand<RiskDetailDto>;

internal sealed class CreateRiskValidator : AbstractValidator<CreateRiskCommand>
{
    public CreateRiskValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.OwnerUserId).RequiredId();
    }
}

internal sealed class UpdateRiskValidator : AbstractValidator<UpdateRiskCommand>
{
    public UpdateRiskValidator()
    {
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.OwnerUserId).RequiredId();
    }
}

internal sealed class SubmitRiskDecisionValidator : AbstractValidator<SubmitRiskDecisionCommand>
{
    public SubmitRiskDecisionValidator()
    {
        RuleFor(x => x.Decision).Must(d => d is "Accept" or "Treat").WithMessage(_ => Texts.T("Accept (chấp nhận) hoặc Treat (xử lý)."));
        RuleFor(x => x.Note).MaximumLength(2000);
    }
}

internal sealed class CloseRiskValidator : AbstractValidator<CloseRiskCommand>
{
    public CloseRiskValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class AddRiskLinkValidator : AbstractValidator<AddRiskLinkCommand>
{
    public AddRiskLinkValidator()
    {
        RuleFor(x => x.SourceType).RequiredText(80);
        RuleFor(x => x.SourceId).RequiredId();
    }
}

/// <summary>Chi tiết rủi ro: nội dung, đánh giá kèm ngưỡng, quyết định, liên kết, sự cố, hành động.</summary>
internal sealed class RiskViews(IRisksDbContext db, IOptions<RiskOptions> options, RiskAccess access)
{
    public RiskAssessmentViewDto View(RiskAssessment a) =>
        new(a.ToDto(), a.Likelihood * a.Impact, options.Value.Find(a.CriteriaVersion)?.Level(a.ResidualLevel)?.Acceptable);

    public async Task<RiskAssessment?> LatestAsync(Guid riskId, CancellationToken cancellationToken) =>
        await db.RiskAssessments.AsNoTracking().Where(a => a.RiskId == riskId).OrderByDescending(a => a.AssessedAt).ThenByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<RiskDetailDto> DetailAsync(Risk risk, CancellationToken cancellationToken)
    {
        var assessments = await db.RiskAssessments.AsNoTracking().Where(a => a.RiskId == risk.Id).OrderByDescending(a => a.AssessedAt)
            .ThenByDescending(a => a.CreatedAt).ToListAsync(cancellationToken);
        var views = assessments.Select(View).ToList();
        var latest = views.FirstOrDefault();
        var reviews = await db.RiskReviews.AsNoTracking().Where(r => r.RiskId == risk.Id).OrderByDescending(r => r.CreatedAt)
            .Select(RiskReviewMappings.Projection).ToListAsync(cancellationToken);
        var links = await db.RiskLinks.AsNoTracking().Where(l => l.RiskId == risk.Id).Select(RiskLinkMappings.Projection).ToListAsync(cancellationToken);
        var incidents = await db.RiskIncidents.AsNoTracking().Where(l => l.RiskId == risk.Id).Select(RiskIncidentMappings.Projection)
            .ToListAsync(cancellationToken);
        var actions = await ActionSummaries.ForAsync(db, db.CorrectiveActions.Where(a => a.RiskId == risk.Id), access.Today, cancellationToken);
        var nextReview = reviews.Where(r => r.Status is "Approved" or "Recorded" && r.NextReviewDate is not null).Select(r => r.NextReviewDate)
            .FirstOrDefault();
        var content = risk.Content;
        return new RiskDetailDto(risk.ToDto(), new RiskContentDto(content.Context, content.Cause, content.Consequence), latest,
            latest?.Acceptable == false, views, reviews, links, incidents, actions, risk.Status == RiskStatus.Monitoring ? nextReview : null);
    }
}

internal sealed class RiskHandlers(
    IRisksDbContext db,
    RiskAccess access,
    RiskViews views,
    IOptions<RiskOptions> options,
    IWorkflowModuleApi workflow,
    IModuleTransaction transaction,
    TimeProvider clock) :
    IQueryHandler<ListRisksQuery, PagedResult<RiskDto>>,
    IQueryHandler<GetRiskQuery, RiskDetailDto>,
    ICommandHandler<CreateRiskCommand, RiskDetailDto>,
    ICommandHandler<UpdateRiskCommand, RiskDetailDto>,
    ICommandHandler<AssessRiskCommand, RiskDetailDto>,
    ICommandHandler<SubmitRiskDecisionCommand, WorkflowInstanceDto>,
    ICommandHandler<FollowUpRiskCommand, RiskDetailDto>,
    ICommandHandler<CloseRiskCommand, RiskDetailDto>,
    ICommandHandler<AddRiskLinkCommand, RiskDetailDto>,
    ICommandHandler<RemoveRiskLinkCommand, RiskDetailDto>,
    ICommandHandler<LinkRiskIncidentCommand, RiskDetailDto>,
    ICommandHandler<UnlinkRiskIncidentCommand, RiskDetailDto>
{
    /// <summary>FR-RSK-001 / UAT-101: quy trình, thiết bị, dự án, đơn vị.</summary>
    private static readonly string[] LinkTypes = ["Equipment", "Project", "Department", "Workflow_Definition"];

    private static readonly SortMap<Risk> Sort = new SortMap<Risk>().Add("code", r => r.Code).Add("name", r => r.Name)
        .Add("createdAt", r => r.CreatedAt).Default("code");

    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Result<PagedResult<RiskDto>>> Handle(ListRisksQuery query, CancellationToken cancellationToken)
    {
        var today = access.Today;
        // Đến hạn xem lại: đang theo dõi và quyết định/kết luận gần nhất có ngày xem lại ≤ hôm nay.
        var due = db.RiskReviews.Where(r => (r.Status == RiskReviewStatus.Approved || r.Status == RiskReviewStatus.Recorded) && r.NextReviewDate != null)
            .GroupBy(r => r.RiskId).Select(g => new { RiskId = g.Key, Date = g.OrderByDescending(r => r.CreatedAt).Select(r => r.NextReviewDate).First() })
            .Where(x => x.Date <= today).Select(x => x.RiskId);
        return await (await access.RisksAsync(db, RiskPermissions.RiskRead, cancellationToken)).AsNoTracking()
            .WhereIf(query.Status is not null, r => r.Status == query.Status)
            .WhereIf(query.OwnerUserId is not null, r => r.OwnerUserId == query.OwnerUserId)
            .WhereIf(query.ReviewDue, r => r.Status == RiskStatus.Monitoring && due.Contains(r.Id))
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), r => r.Code.Contains(query.Search!.Trim()) || r.Name.Contains(query.Search!.Trim()))
            .ToPageAsync(query.Page, Sort, RiskMappings.Projection, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(GetRiskQuery query, CancellationToken cancellationToken)
    {
        var risk = await access.FindRiskAsync(db, RiskPermissions.RiskRead, query.Id, false, cancellationToken);
        return risk is null ? CommonErrors.NotFound(nameof(Risk)) : await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(CreateRiskCommand command, CancellationToken cancellationToken)
    {
        if (!await access.IsActiveUserAsync(command.OwnerUserId, cancellationToken)) return RiskErrors.UserNotActive;
        var code = command.Code.Trim();
        if (await db.Risks.AnyAsync(r => r.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Risk), code);
        var risk = Risk.Create(access.CompanyId, code, command.Name, command.OwnerUserId,
            RiskContent.Create(command.Context, command.Cause, command.Consequence));
        db.Risks.Add(risk);
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(UpdateRiskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var risk = loaded.Value;
        if (!await access.IsActiveUserAsync(command.OwnerUserId, cancellationToken)) return RiskErrors.UserNotActive;
        if (risk.OwnerUserId != command.OwnerUserId)
            db.RecordAccess(RiskSources.Risk, risk.Id, "Change_Owner", new { from = risk.OwnerUserId, to = command.OwnerUserId });
        risk.Update(command.Name, command.OwnerUserId, RiskContent.Create(command.Context, command.Cause, command.Consequence));
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(AssessRiskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var risk = loaded.Value;
        // FR-RSK-002: thang có phiên bản; mức theo thang tại lúc đánh giá được lưu lại.
        var criteria = options.Value.Find(options.Value.CurrentCriteriaVersion);
        if (criteria is null || criteria.LikelihoodMax < 1 || criteria.ImpactMax < 1) return RiskErrors.CriteriaNotConfigured;
        if (command.Likelihood < 1 || command.Likelihood > criteria.LikelihoodMax) return RiskErrors.ScoreOutOfScale("likelihood", criteria.LikelihoodMax);
        if (command.Impact < 1 || command.Impact > criteria.ImpactMax) return RiskErrors.ScoreOutOfScale("impact", criteria.ImpactMax);
        var level = criteria.LevelOf(command.Likelihood * command.Impact);
        if (level is null) return RiskErrors.CriteriaNotConfigured;
        risk.Assessed();
        db.RiskAssessments.Add(RiskAssessment.Create(risk.CompanyId, risk.Id, criteria.Version, command.Likelihood, command.Impact, level.Code, Now));
        db.LockForUpdate(risk);
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitRiskDecisionCommand command, CancellationToken cancellationToken)
    {
        var risk = await access.FindRiskAsync(db, RiskPermissions.RiskSubmit, command.Id, true, cancellationToken);
        if (risk is null) return CommonErrors.NotFound(nameof(Risk));
        var version = db.CheckAndTrackVersion(risk, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var decision = Enum.Parse<RiskReviewDecision>(command.Decision);
        var latest = await views.LatestAsync(risk.Id, cancellationToken);
        if (latest is null) return RiskErrors.NotAssessed; // AC15: đánh giá trước khi quyết định
        if (decision == RiskReviewDecision.Accept && command.NextReviewDate is { } next && next < access.Today) return RiskErrors.NextReviewInPast;
        var drafts = await db.CorrectiveActions.Where(a => a.RiskId == risk.Id && a.Status == CorrectiveActionStatus.Draft).ToListAsync(cancellationToken);
        if (decision == RiskReviewDecision.Treat && drafts.Count == 0) return RiskErrors.NoDraftActions;
        var review = RiskReview.Create(risk.CompanyId, risk.Id, latest.Id, decision, command.Note,
            decision == RiskReviewDecision.Accept ? command.NextReviewDate : null);
        risk.SubmitDecision(decision);
        if (decision == RiskReviewDecision.Treat) drafts.ForEach(a => a.Submit());
        db.RiskReviews.Add(review);
        // B2 (SQ00): quyết định + hành động + quy trình SYS trong cùng một giao dịch (SYS chụp phiên bản từ bản vừa lưu).
        return await transaction.SaveAndRunAsync(db, () => workflow.SubmitAsync(RiskReviewWorkflow.Type, review.Id, cancellationToken),
            cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(FollowUpRiskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var risk = loaded.Value;
        if (risk.Status != RiskStatus.Treating) return RiskErrors.WrongStatus;
        if (command.NextReviewDate < access.Today) return RiskErrors.NextReviewInPast;
        var actions = await db.CorrectiveActions.AsNoTracking().Where(a => a.RiskId == risk.Id).ToListAsync(cancellationToken);
        if (actions.Any(a => !a.IsFinished)) return RiskErrors.ActionsStillOpen;
        if (!actions.Any(a => a.Status == CorrectiveActionStatus.Closed)) return RiskErrors.NoEffectiveAction;
        // AC15: đánh giá rủi ro còn lại sau khi hành động cuối cùng kết thúc.
        var lastFinished = actions.Max(a => a.UpdatedAt ?? a.CreatedAt);
        var latest = await views.LatestAsync(risk.Id, cancellationToken);
        if (latest is null || latest.AssessedAt < lastFinished) return RiskErrors.ResidualAssessmentRequired;
        var review = RiskReview.Create(risk.CompanyId, risk.Id, latest.Id, RiskReviewDecision.Follow_Up, command.Note, command.NextReviewDate);
        review.Recorded(Now);
        db.RiskReviews.Add(review);
        risk.FollowUp();
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(CloseRiskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var risk = loaded.Value;
        if (await db.CorrectiveActions.AnyAsync(a => a.RiskId == risk.Id && a.Status != CorrectiveActionStatus.Closed
                                                     && a.Status != CorrectiveActionStatus.Cancelled, cancellationToken))
            return RiskErrors.ActionsStillOpen;
        // C12: vượt ngưỡng = lần đánh giá gần nhất có mức "không chấp nhận được" theo thang của phiên bản tiêu chí lúc đánh giá.
        var latest = await views.LatestAsync(risk.Id, cancellationToken);
        var aboveThreshold = latest is not null && views.View(latest).Acceptable == false;
        var approved = aboveThreshold && await db.RiskReviews.AnyAsync(r => r.RiskId == risk.Id && r.Status == RiskReviewStatus.Approved, cancellationToken);
        risk.Close(aboveThreshold, approved);
        db.RecordAccess(RiskSources.Risk, risk.Id, "Close", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(AddRiskLinkCommand command, CancellationToken cancellationToken)
    {
        var risk = await access.FindRiskAsync(db, RiskPermissions.RiskManage, command.RiskId, false, cancellationToken);
        if (risk is null) return CommonErrors.NotFound(nameof(Risk));
        if (risk.IsClosed) return RiskErrors.RiskLocked;
        var type = command.SourceType.Trim();
        if (!LinkTypes.Contains(type, StringComparer.Ordinal)) return RiskErrors.SourceTypeNotSupported(type);
        // Quy tắc 11: liên kết đa loại – kiểm tra tồn tại và quyền xem ở phân hệ nguồn.
        var provider = access.Provider(type);
        if (provider is null) return RiskErrors.SourceTypeNotSupported(type);
        if (!await provider.ExistsAsync(command.SourceId, cancellationToken) || !await provider.CanReadAsync(command.SourceId, cancellationToken))
            return CommonErrors.ReferenceNotFound(type, "sourceId");
        if (await db.RiskLinks.AnyAsync(l => l.RiskId == risk.Id && l.SourceType == type && l.SourceId == command.SourceId
                                             && l.Status == RiskLinkStatus.Active, cancellationToken))
            return RiskErrors.LinkExists;
        db.RiskLinks.Add(RiskLink.Create(risk.CompanyId, risk.Id, type, command.SourceId));
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(RemoveRiskLinkCommand command, CancellationToken cancellationToken)
    {
        var link = await db.RiskLinks.FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        var risk = link is null ? null : await access.FindRiskAsync(db, RiskPermissions.RiskManage, link.RiskId, false, cancellationToken);
        if (link is null || risk is null) return CommonErrors.NotFound(nameof(RiskLink));
        link.Remove();
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(LinkRiskIncidentCommand command, CancellationToken cancellationToken)
    {
        var risk = await access.FindRiskAsync(db, RiskPermissions.RiskManage, command.RiskId, false, cancellationToken);
        if (risk is null) return CommonErrors.NotFound(nameof(Risk));
        if (risk.IsClosed) return RiskErrors.RiskLocked;
        if (await access.FindIncidentAsync(db, RiskPermissions.IncidentRead, command.IncidentId, false, cancellationToken) is null)
            return CommonErrors.ReferenceNotFound(nameof(Incident), "incidentId");
        if (await db.RiskIncidents.AnyAsync(l => l.RiskId == risk.Id && l.IncidentId == command.IncidentId && l.Status == RiskIncidentStatus.Active,
                cancellationToken))
            return RiskErrors.LinkExists;
        db.RiskIncidents.Add(RiskIncident.Create(risk.CompanyId, risk.Id, command.IncidentId));
        var tracked = await db.Risks.FirstAsync(r => r.Id == risk.Id, cancellationToken);
        db.LockForUpdate(tracked); // hai lệnh liên kết cùng cặp song song: tuần tự hóa
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(tracked, cancellationToken);
    }

    public async Task<Result<RiskDetailDto>> Handle(UnlinkRiskIncidentCommand command, CancellationToken cancellationToken)
    {
        var link = await db.RiskIncidents.FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        var risk = link is null ? null : await access.FindRiskAsync(db, RiskPermissions.RiskManage, link.RiskId, false, cancellationToken);
        if (link is null || risk is null) return CommonErrors.NotFound(nameof(RiskIncident));
        link.Remove();
        await db.SaveChangesAsync(cancellationToken);
        return await views.DetailAsync(risk, cancellationToken);
    }

    private async Task<Result<Risk>> LoadAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var risk = await access.FindRiskAsync(db, RiskPermissions.RiskManage, id, true, cancellationToken);
        if (risk is null) return CommonErrors.NotFound(nameof(Risk));
        var version = db.CheckAndTrackVersion(risk, rowVersion);
        return version.IsFailure ? version.Error : risk;
    }

}

/// <summary>
/// Quyết định rủi ro là hồ sơ nguồn quy trình duyệt (Resource_Type = "Risk_Review", API-RSK-05, FR-RSK-003 – chốt 2026-11-12).
/// Duyệt Accept → theo dõi (ngày xem lại); duyệt Treat → hành động trong bó được mở; từ chối/trả/hủy → hành động về nháp, rủi ro về trạng thái trước.
/// Phiên bản = mã băm quyết định + nội dung các hành động trong bó (BR-WF-01); người lập = người trình.
/// </summary>
internal sealed class RiskReviewWorkflow(IRisksDbContext db, TimeProvider clock, ILogger<RiskReviewWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Risk_Review";

    public string ResourceType => Type;

    private async Task<(string Version, decimal? Amount)> VersionAsync(RiskReview review, CancellationToken cancellationToken)
    {
        var bundle = await (from a in db.CorrectiveActions.AsNoTracking()
                            join d in db.CorrectiveActionDetails.AsNoTracking() on a.Id equals d.CorrectiveActionId
                            where a.RiskId == review.RiskId && a.Status == CorrectiveActionStatus.Pending_Approval
                            orderby a.Id
                            select new { a.Id, a.OwnerUserId, a.DueDate, a.ProjectTaskId, d.Title, d.Description, d.EstimatedCost, d.CurrencyCode })
            .ToListAsync(cancellationToken);
        var text = string.Join("|", review.Id, review.Decision, review.RiskAssessmentId, review.Note, review.NextReviewDate,
            string.Join(";", bundle.Select(b => $"{b.Id}:{b.OwnerUserId}:{b.DueDate:yyyy-MM-dd}:{b.ProjectTaskId}:{b.Title}:{b.Description}:{b.EstimatedCost}:{b.CurrencyCode}")));
        // Hạn mức duyệt (NV-02 minAmount) chỉ khi mọi chi phí dự kiến cùng một tiền tệ (không quy đổi – BR-FIN-02).
        var currencies = bundle.Where(b => b.EstimatedCost is not null).Select(b => b.CurrencyCode).Distinct().ToList();
        decimal? amount = currencies.Count == 1 ? bundle.Sum(b => b.EstimatedCost ?? 0) : null;
        return (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))), amount);
    }

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var review = await db.RiskReviews.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (review is null) return CommonErrors.NotFound(nameof(RiskReview));
        if (!review.IsPending || !await db.Risks.AnyAsync(r => r.Id == review.RiskId && r.Status == RiskStatus.Pending_Decision, cancellationToken))
            return RiskErrors.WrongStatus;
        var (version, amount) = await VersionAsync(review, cancellationToken);
        return new WorkflowResourceSnapshot(version, review.CreatedByUserId, amount);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var review = await db.RiskReviews.FirstOrDefaultAsync(r => r.Id == completion.ResourceId, cancellationToken);
        if (review is null || !review.IsPending) return; // đã xử lý
        var risk = await db.Risks.FirstAsync(r => r.Id == review.RiskId, cancellationToken);
        var bundle = await db.CorrectiveActions.Where(a => a.RiskId == risk.Id && a.Status == CorrectiveActionStatus.Pending_Approval)
            .ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        if (completion.Outcome == WorkflowOutcome.Approved && (await VersionAsync(review, cancellationToken)).Version == completion.ResourceVersion)
        {
            review.Approve(now);
            risk.DecisionApproved(review.Decision);
            var ids = bundle.Select(a => a.Id).ToList();
            var details = await db.CorrectiveActionDetails.Where(d => ids.Contains(d.CorrectiveActionId)).ToListAsync(cancellationToken);
            foreach (var action in bundle) action.Approve();
            foreach (var detail in details) detail.ApprovedBy(review.Id);
        }
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Quyết định rủi ro {ReviewId} đổi sau khi trình (quy trình {InstanceId}): không áp.", review.Id, completion.InstanceId);
            review.Reject(now);
            foreach (var action in bundle) action.ReturnToDraft();
            risk.DecisionReturned(await db.CorrectiveActions.AnyAsync(a => a.RiskId == risk.Id && (a.Status == CorrectiveActionStatus.Open
                || a.Status == CorrectiveActionStatus.In_Progress || a.Status == CorrectiveActionStatus.Completed), cancellationToken));
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
