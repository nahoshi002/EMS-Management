using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Risks.Application.Actions;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Risks.Domain;
using Ems.SharedKernel.Time;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Risks.Application.Incidents;

// FR-RSK-004 (UAT-104), FR-RSK-005 (UAT-105), BR-RSK-01, SQ10, AC07 – chốt 2026-11-12.

[RequirePermission(RiskPermissions.IncidentRead)]
/// <summary>Search: theo nội dung sự cố (mô tả, ảnh hưởng, phản ứng ban đầu – lưu JSON, xem <see cref="ContentSearch"/>).</summary>
/// <param name="OccurredFrom">Xảy ra từ ngày (giờ Việt Nam), bỏ sự cố đã hủy – thẻ trang chủ RSK.Incidents_Month.</param>
public sealed record ListIncidentsQuery(PageRequest Page, IncidentStatus? Status, Guid? CaseId, Guid? EquipmentId, string? Search = null,
    DateOnly? OccurredFrom = null) : IQuery<PagedResult<IncidentDto>>;

[RequirePermission(RiskPermissions.IncidentRead)]
public sealed record GetIncidentQuery(Guid Id) : IQuery<IncidentDetailDto>;

/// <summary>FR-RSK-004; từ hồ sơ khiếu nại đang xử lý (SQ10 "Lập sự cố và hành động liên kết").</summary>
[RequirePermission(RiskPermissions.IncidentReport)]
public sealed record CreateIncidentCommand(Guid? EquipmentId, Guid? CaseId, DateTimeOffset OccurredAt, string Description, string Impact,
    string InitialResponse) : ICommand<IncidentDetailDto>;

[RequirePermission(RiskPermissions.IncidentRead)]
public sealed record UpdateIncidentCommand(Guid Id, byte[] RowVersion, DateTimeOffset OccurredAt, string Description, string Impact,
    string InitialResponse) : ICommand<IncidentDetailDto>;

[RequirePermission(RiskPermissions.IncidentManage)]
public sealed record InvestigateIncidentCommand(Guid Id, byte[] RowVersion) : ICommand<IncidentDetailDto>;

/// <summary>FR-RSK-005: nguyên nhân gốc, kết luận; cần bằng chứng DOC liên kết nguồn Incident.</summary>
[RequirePermission(RiskPermissions.IncidentManage)]
public sealed record SubmitIncidentAnalysisCommand(Guid Id, byte[] RowVersion, string RootCause, string Conclusion) : ICommand<IncidentDetailDto>;

[RequirePermission(RiskPermissions.IncidentConfirm)]
public sealed record ConfirmIncidentAnalysisCommand(Guid Id, byte[] RowVersion) : ICommand<IncidentDetailDto>;

[RequirePermission(RiskPermissions.IncidentConfirm)]
public sealed record ReturnIncidentAnalysisCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<IncidentDetailDto>;

[RequirePermission(RiskPermissions.IncidentManage)]
public sealed record CloseIncidentCommand(Guid Id, byte[] RowVersion) : ICommand<IncidentDetailDto>;

[RequirePermission(RiskPermissions.IncidentManage)]
public sealed record CancelIncidentCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<IncidentDetailDto>;

internal sealed class ReturnAnalysisValidator : AbstractValidator<ReturnIncidentAnalysisCommand>
{
    public ReturnAnalysisValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class CancelIncidentValidator : AbstractValidator<CancelIncidentCommand>
{
    public CancelIncidentValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class IncidentHandlers(
    IRisksDbContext db,
    RiskAccess access,
    ICaseModuleApi cases,
    IDocumentsModuleApi documents,
    ICurrentUser currentUser,
    TimeProvider clock) :
    IQueryHandler<ListIncidentsQuery, PagedResult<IncidentDto>>,
    IQueryHandler<GetIncidentQuery, IncidentDetailDto>,
    ICommandHandler<CreateIncidentCommand, IncidentDetailDto>,
    ICommandHandler<UpdateIncidentCommand, IncidentDetailDto>,
    ICommandHandler<InvestigateIncidentCommand, IncidentDetailDto>,
    ICommandHandler<SubmitIncidentAnalysisCommand, IncidentDetailDto>,
    ICommandHandler<ConfirmIncidentAnalysisCommand, IncidentDetailDto>,
    ICommandHandler<ReturnIncidentAnalysisCommand, IncidentDetailDto>,
    ICommandHandler<CloseIncidentCommand, IncidentDetailDto>,
    ICommandHandler<CancelIncidentCommand, IncidentDetailDto>
{
    private static readonly SortMap<Incident> Sort = new SortMap<Incident>().Add("occurredAt", i => i.OccurredAt).Add("createdAt", i => i.CreatedAt)
        .Default("-occurredAt");

    public async Task<Result<PagedResult<IncidentDto>>> Handle(ListIncidentsQuery query, CancellationToken cancellationToken)
    {
        var fragment = string.IsNullOrWhiteSpace(query.Search) ? null : ContentSearch.Fragment(query.Search);
        var occurredFrom = query.OccurredFrom is { } from ? EmsTime.StartOfLocalDayUtc(from) : (DateTimeOffset?)null;
        return await (await access.IncidentsAsync(db, RiskPermissions.IncidentRead, cancellationToken)).AsNoTracking()
            .WhereIf(fragment is not null, i => i.Description.Contains(fragment!))
            .WhereIf(occurredFrom is not null, i => i.OccurredAt >= occurredFrom && i.Status != IncidentStatus.Cancelled)
            .WhereIf(query.Status is not null, i => i.Status == query.Status)
            .WhereIf(query.CaseId is not null, i => i.CaseId == query.CaseId)
            .WhereIf(query.EquipmentId is not null, i => i.EquipmentId == query.EquipmentId)
            .ToPageAsync(query.Page, Sort, IncidentMappings.Projection, cancellationToken);
    }

    public async Task<Result<IncidentDetailDto>> Handle(GetIncidentQuery query, CancellationToken cancellationToken)
    {
        var incident = await access.FindIncidentAsync(db, RiskPermissions.IncidentRead, query.Id, false, cancellationToken);
        return incident is null ? CommonErrors.NotFound(nameof(Incident)) : await DetailAsync(incident, cancellationToken);
    }

    public async Task<Result<IncidentDetailDto>> Handle(CreateIncidentCommand command, CancellationToken cancellationToken)
    {
        if (command.OccurredAt > clock.GetUtcNow()) return RiskErrors.OccurredInFuture; // BR-RSK-01: sự cố là việc đã xảy ra
        var content = IncidentContent.Create(command.Description, command.Impact, command.InitialResponse);
        // Quy tắc 11 / FK sổ 06 khác phân hệ: thiết bị (AST) và hồ sơ khiếu nại (CASE) tồn tại và người lập xem được.
        if (command.EquipmentId is { } equipmentId)
        {
            var provider = access.Provider("Equipment");
            if (provider is null || !await provider.ExistsAsync(equipmentId, cancellationToken) || !await provider.CanReadAsync(equipmentId, cancellationToken))
                return CommonErrors.ReferenceNotFound("Equipment", "equipmentId");
        }
        if (command.CaseId is { } caseId)
        {
            var info = await cases.GetCaseAsync(caseId, cancellationToken);
            if (info is null || !await access.CanReadCaseAsync(caseId, cancellationToken)) return CommonErrors.ReferenceNotFound("Case", "caseId");
            if (!info.IsWorking) return RiskErrors.CaseNotWorking; // SQ10: lập trong quá trình xử lý hồ sơ
        }
        var incident = Incident.Create(currentUser.CompanyId, command.EquipmentId, command.CaseId, command.OccurredAt, content);
        db.Incidents.Add(incident);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(incident, cancellationToken);
    }

    public async Task<Result<IncidentDetailDto>> Handle(UpdateIncidentCommand command, CancellationToken cancellationToken)
    {
        var incident = await access.FindIncidentAsync(db, RiskPermissions.IncidentRead, command.Id, true, cancellationToken);
        if (incident is null) return CommonErrors.NotFound(nameof(Incident));
        // Người lập sửa khi còn Reported; người có quyền quản lý sửa khi còn điều tra.
        var manager = await access.FindIncidentAsync(db, RiskPermissions.IncidentManage, incident.Id, false, cancellationToken) is not null;
        if (!manager && !(incident.CreatedByUserId == access.Me && incident.Status == IncidentStatus.Reported))
            return Error.Forbidden("FORBIDDEN", "Cần quyền quản lý sự cố.");
        var version = db.CheckAndTrackVersion(incident, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.OccurredAt > clock.GetUtcNow()) return RiskErrors.OccurredInFuture;
        incident.Describe(command.OccurredAt, IncidentContent.Create(command.Description, command.Impact, command.InitialResponse));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(incident, cancellationToken);
    }

    public Task<Result<IncidentDetailDto>> Handle(InvestigateIncidentCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.Id, command.RowVersion, RiskPermissions.IncidentManage, i =>
        {
            if (i.Status != IncidentStatus.Reported) return RiskErrors.WrongStatus;
            i.Investigate();
            return Result.Success();
        }, cancellationToken);

    public async Task<Result<IncidentDetailDto>> Handle(SubmitIncidentAnalysisCommand command, CancellationToken cancellationToken)
    {
        var analysis = IncidentAnalysis.Create(command.RootCause, command.Conclusion, access.Me);
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.IncidentManage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var incident = loaded.Value;
        if (!incident.IsOpenForAnalysis) return RiskErrors.IncidentLocked;
        // FR-RSK-005: lưu nguyên nhân gốc, bằng chứng và kết luận.
        if ((await documents.GetLinkedDocumentsAsync(RiskSources.Incident, incident.Id, access.Today, cancellationToken)).Count == 0)
            return RiskErrors.EvidenceRequired;
        incident.SubmitAnalysis(analysis);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(incident, cancellationToken);
    }

    public async Task<Result<IncidentDetailDto>> Handle(ConfirmIncidentAnalysisCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.IncidentConfirm, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var incident = loaded.Value;
        if (incident.Status != IncidentStatus.Pending_Confirmation) return RiskErrors.WrongStatus;
        if (incident.Analysis?.AnalystUserId == access.Me) return RiskErrors.SelfConfirm; // FR-RSK-005: người có trách nhiệm xác nhận
        incident.Confirm();
        db.RecordAccess(RiskSources.Incident, incident.Id, "Confirm_Analysis");
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(incident, cancellationToken);
    }

    public async Task<Result<IncidentDetailDto>> Handle(ReturnIncidentAnalysisCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.IncidentConfirm, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var incident = loaded.Value;
        if (incident.Status != IncidentStatus.Pending_Confirmation) return RiskErrors.WrongStatus;
        if (incident.Analysis?.AnalystUserId == access.Me) return RiskErrors.SelfConfirm;
        incident.ReturnAnalysis();
        db.RecordAccess(RiskSources.Incident, incident.Id, "Return_Analysis", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(incident, cancellationToken);
    }

    /// <summary>AC07: đóng sự cố là kết quả riêng – hành động chưa đạt vẫn mở và được theo dõi.</summary>
    public Task<Result<IncidentDetailDto>> Handle(CloseIncidentCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.Id, command.RowVersion, RiskPermissions.IncidentManage, i =>
        {
            if (i.Status != IncidentStatus.Resolved) return RiskErrors.WrongStatus;
            i.Close();
            return Result.Success();
        }, cancellationToken);

    public async Task<Result<IncidentDetailDto>> Handle(CancelIncidentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, RiskPermissions.IncidentManage, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var incident = loaded.Value;
        if (incident.Status != IncidentStatus.Reported) return RiskErrors.WrongStatus;
        if (await db.CorrectiveActions.AnyAsync(a => a.IncidentId == incident.Id && a.Status != CorrectiveActionStatus.Cancelled, cancellationToken))
            return RiskErrors.ActionsStillOpen;
        incident.Cancel();
        db.RecordAccess(RiskSources.Incident, incident.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(incident, cancellationToken);
    }

    private async Task<Result<IncidentDetailDto>> ChangeAsync(Guid id, byte[] rowVersion, string permission, Func<Incident, Result> change,
        CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, rowVersion, permission, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var changed = change(loaded.Value);
        if (changed.IsFailure) return changed.Error;
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(loaded.Value, cancellationToken);
    }

    private async Task<Result<Incident>> LoadAsync(Guid id, byte[] rowVersion, string permission, CancellationToken cancellationToken)
    {
        var incident = await access.FindIncidentAsync(db, permission, id, true, cancellationToken);
        if (incident is null) return CommonErrors.NotFound(nameof(Incident));
        var version = db.CheckAndTrackVersion(incident, rowVersion);
        return version.IsFailure ? version.Error : incident;
    }

    private async Task<IncidentDetailDto> DetailAsync(Incident incident, CancellationToken cancellationToken)
    {
        var risks = await db.RiskIncidents.AsNoTracking().Where(l => l.IncidentId == incident.Id).Select(RiskIncidentMappings.Projection)
            .ToListAsync(cancellationToken);
        var actions = await ActionSummaries.ForAsync(db, db.CorrectiveActions.Where(a => a.IncidentId == incident.Id), access.Today, cancellationToken);
        var content = incident.Content;
        var analysis = incident.Analysis;
        return new IncidentDetailDto(incident.ToDto(), new IncidentContentDto(content.Description, content.Impact, content.InitialResponse),
            analysis is null ? null : new IncidentAnalysisDto(analysis.RootCause, analysis.Conclusion, analysis.AnalystUserId), incident.CreatedByUserId,
            risks, actions);
    }
}
