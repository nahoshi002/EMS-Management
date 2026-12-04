using System.Text.Json;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Customers.Application.Opportunities;

// FR-CRM-004 (giai đoạn, giá trị, xác suất, lý do kết thúc; giá trị dự kiến tách khỏi doanh thu thực tế – UAT-110), CL11 Opportunity_Change_Stage(), UI-CRM-02.

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListOpportunitiesQuery(Guid CustomerId, OpportunityStatus? Status) : IQuery<IReadOnlyList<OpportunityViewDto>>;

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record GetOpportunityQuery(Guid Id) : IQuery<OpportunityViewDto>;

[RequirePermission(CustomerPermissions.OpportunityManage)]
public sealed record CreateOpportunityCommand(Guid CustomerId, string Name, string Stage, decimal? ExpectedAmount, decimal? Probability,
    DateOnly? ExpectedCloseDate) : ICommand<OpportunityViewDto>;

/// <summary>If-Match. Đổi giai đoạn ghi Audit_Log (trước/sau).</summary>
[RequirePermission(CustomerPermissions.OpportunityManage)]
public sealed record UpdateOpportunityCommand(Guid Id, byte[] RowVersion, string Name, string Stage, decimal? ExpectedAmount, decimal? Probability,
    DateOnly? ExpectedCloseDate) : ICommand<OpportunityViewDto>;

/// <summary>Kết thúc: Won, Lost, Cancelled – lý do bắt buộc (Audit_Log, chốt 2026-11-12).</summary>
[RequirePermission(CustomerPermissions.OpportunityManage)]
public sealed record CloseOpportunityCommand(Guid Id, byte[] RowVersion, string Outcome, string Reason) : ICommand<OpportunityViewDto>;

internal sealed class CreateOpportunityValidator : AbstractValidator<CreateOpportunityCommand>
{
    public CreateOpportunityValidator()
    {
        RuleFor(x => x.CustomerId).RequiredId();
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.Stage).RequiredText(50);
        RuleFor(x => x.ExpectedAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Probability).InclusiveBetween(0, 100);
    }
}

internal sealed class UpdateOpportunityValidator : AbstractValidator<UpdateOpportunityCommand>
{
    public UpdateOpportunityValidator()
    {
        RuleFor(x => x.Name).RequiredText(300);
        RuleFor(x => x.Stage).RequiredText(50);
        RuleFor(x => x.ExpectedAmount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Probability).InclusiveBetween(0, 100);
    }
}

internal sealed class CloseOpportunityValidator : AbstractValidator<CloseOpportunityCommand>
{
    public CloseOpportunityValidator()
    {
        RuleFor(x => x.Outcome).Must(o => o is "Won" or "Lost" or "Cancelled").WithMessage(_ => Texts.T("Won, Lost hoặc Cancelled."));
        RuleFor(x => x.Reason).RequiredText(1000);
    }
}

internal sealed class OpportunityHandlers(ICustomersDbContext db, CustomerAccess access, IOptions<CrmOptions> options) :
    IQueryHandler<ListOpportunitiesQuery, IReadOnlyList<OpportunityViewDto>>,
    IQueryHandler<GetOpportunityQuery, OpportunityViewDto>,
    ICommandHandler<CreateOpportunityCommand, OpportunityViewDto>,
    ICommandHandler<UpdateOpportunityCommand, OpportunityViewDto>,
    ICommandHandler<CloseOpportunityCommand, OpportunityViewDto>
{
    public const string CloseAction = "Close";

    public async Task<Result<IReadOnlyList<OpportunityViewDto>>> Handle(ListOpportunitiesQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(db, CustomerPermissions.CustomerRead, query.CustomerId, cancellationToken)
            || !await db.Customers.AnyAsync(c => c.Id == query.CustomerId, cancellationToken))
            return CommonErrors.NotFound(nameof(Customer));
        var items = await db.Opportunities.AsNoTracking().Where(o => o.CustomerId == query.CustomerId)
            .Where(o => query.Status == null || o.Status == query.Status).OrderByDescending(o => o.CreatedAt).ToListAsync(cancellationToken);
        return (await ViewsAsync(db, items, cancellationToken)).ToList();
    }

    public async Task<Result<OpportunityViewDto>> Handle(GetOpportunityQuery query, CancellationToken cancellationToken)
    {
        var opportunity = await FindAsync(query.Id, CustomerPermissions.CustomerRead, cancellationToken);
        return opportunity is null ? CommonErrors.NotFound(nameof(Opportunity)) : (await ViewsAsync(db, [opportunity], cancellationToken))[0];
    }

    public async Task<Result<OpportunityViewDto>> Handle(CreateOpportunityCommand command, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == command.CustomerId, cancellationToken);
        if (customer is null || !await access.CanAccessAsync(db, CustomerPermissions.OpportunityManage, customer.Id, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Customer), "customerId");
        if (!customer.IsActive) return CustomerErrors.CustomerNotActive;
        var stage = Stage(command.Stage);
        if (stage.IsFailure) return stage.Error;
        var opportunity = Opportunity.Create(customer.CompanyId, customer.Id, command.Name, stage.Value, command.ExpectedAmount, command.Probability,
            command.ExpectedCloseDate);
        db.Opportunities.Add(opportunity);
        await db.SaveChangesAsync(cancellationToken);
        return new OpportunityViewDto(opportunity.ToDto(), null, null);
    }

    public async Task<Result<OpportunityViewDto>> Handle(UpdateOpportunityCommand command, CancellationToken cancellationToken)
    {
        var opportunity = await FindAsync(command.Id, CustomerPermissions.OpportunityManage, cancellationToken, track: true);
        if (opportunity is null) return CommonErrors.NotFound(nameof(Opportunity));
        var version = db.CheckAndTrackVersion(opportunity, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!opportunity.IsOpen) return CustomerErrors.OpportunityClosed;
        var stage = Stage(command.Stage);
        if (stage.IsFailure) return stage.Error;
        if (stage.Value != opportunity.Stage)
            db.RecordAccess("Opportunity", opportunity.Id, "Change_Stage", new { from = opportunity.Stage, to = stage.Value });
        opportunity.Update(command.Name, stage.Value, command.ExpectedAmount, command.Probability, command.ExpectedCloseDate);
        await db.SaveChangesAsync(cancellationToken);
        return new OpportunityViewDto(opportunity.ToDto(), null, null);
    }

    public async Task<Result<OpportunityViewDto>> Handle(CloseOpportunityCommand command, CancellationToken cancellationToken)
    {
        var opportunity = await FindAsync(command.Id, CustomerPermissions.OpportunityManage, cancellationToken, track: true);
        if (opportunity is null) return CommonErrors.NotFound(nameof(Opportunity));
        var version = db.CheckAndTrackVersion(opportunity, command.RowVersion);
        if (version.IsFailure) return version.Error;
        opportunity.Close(Enum.Parse<OpportunityStatus>(command.Outcome));
        db.RecordAccess("Opportunity", opportunity.Id, CloseAction, new { outcome = command.Outcome, reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewsAsync(db, [opportunity], cancellationToken))[0];
    }

    /// <summary>Giai đoạn phải có trong danh mục cấu hình (so không phân biệt hoa thường, lưu đúng cách viết của danh mục).</summary>
    private Result<string> Stage(string stage)
    {
        var match = options.Value.OpportunityStages.FirstOrDefault(s => string.Equals(s, stage.Trim(), StringComparison.OrdinalIgnoreCase));
        return match is null ? CustomerErrors.StageNotConfigured(stage.Trim()) : match;
    }

    private async Task<Opportunity?> FindAsync(Guid id, string permission, CancellationToken cancellationToken, bool track = false)
    {
        var opportunity = await (track ? db.Opportunities : db.Opportunities.AsNoTracking()).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        return opportunity is not null && await access.CanAccessAsync(db, permission, opportunity.CustomerId, cancellationToken) ? opportunity : null;
    }

    /// <summary>Lý do kết thúc đọc từ Audit_Log (thao tác "Close").</summary>
    internal static async Task<IReadOnlyList<OpportunityViewDto>> ViewsAsync(ICustomersDbContext db, IReadOnlyList<Opportunity> items,
        CancellationToken cancellationToken)
    {
        var closedIds = items.Where(o => !o.IsOpen).Select(o => o.Id).ToList();
        IReadOnlyList<AuditTrailEntry> closes = closedIds.Count == 0 ? [] : await db.ReadAuditAsync("Opportunity", CloseAction, closedIds, cancellationToken);
        var latest = closes.GroupBy(c => c.ResourceId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.OccurredAt).First());
        return items.Select(o => latest.TryGetValue(o.Id, out var entry)
            ? new OpportunityViewDto(o.ToDto(), ReasonOf(entry.Details), entry.OccurredAt)
            : new OpportunityViewDto(o.ToDto(), null, null)).ToList();
    }

    private static string? ReasonOf(string? details)
    {
        if (string.IsNullOrEmpty(details)) return null;
        using var json = JsonDocument.Parse(details);
        return json.RootElement.TryGetProperty("reason", out var reason) ? reason.GetString() : null;
    }
}
