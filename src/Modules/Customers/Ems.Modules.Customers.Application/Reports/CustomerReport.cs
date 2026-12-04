using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Finance.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Customers.Application.Reports;

// FR-CRM-008 (mới, duy trì, cơ hội, chất lượng chăm sóc; chỉ số ghi rõ thời kỳ và tập khách hàng được tính – UAT-114), FR-CRM-004 (giá trị dự kiến tách
// doanh thu thực tế – UAT-110), API-CRM-06.

/// <summary>Kỳ [From, To] theo ngày giờ Việt Nam (tính cả ngày To).</summary>
[RequirePermission(CustomerPermissions.ReportRead)]
public sealed record GetCustomerReportQuery(DateOnly From, DateOnly To, string? Segment, Guid? OwnerUserId) : IQuery<CustomerReportDto>;

internal sealed class GetCustomerReportValidator : AbstractValidator<GetCustomerReportQuery>
{
    public GetCustomerReportValidator() => RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("To phải không trước From."));
}

internal sealed class CustomerReportHandler(ICustomersDbContext db, CustomerAccess access, IFinanceModuleApi finance, TimeProvider clock)
    : IQueryHandler<GetCustomerReportQuery, CustomerReportDto>
{
    public const string AmountNote =
        "Giá trị cơ hội là dự kiến (Opportunity_Expected_Amount – sổ 06 không có mã tiền tệ), không phải doanh thu; có trọng số = giá trị × xác suất "
        + "(cơ hội không ghi xác suất không tính). Tiền đã thu lấy từ công nợ phải thu FIN theo từng tiền tệ, lũy kế tới thời điểm lập.";

    public async Task<Result<CustomerReportDto>> Handle(GetCustomerReportQuery query, CancellationToken cancellationToken)
    {
        var from = EmsTime.StartOfLocalDayUtc(query.From);
        var to = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var now = clock.GetUtcNow();
        var scope = (await access.CustomerIdsAsync(db, CustomerPermissions.ReportRead, cancellationToken))?.ToList();
        var segment = query.Segment?.Trim();

        // Tập khách hàng được tính: trong phạm vi quyền báo cáo, đã duyệt (Active/Inactive), không gồm nháp và hồ sơ đã hợp nhất.
        var customers = await db.Customers.AsNoTracking()
            .Where(c => c.Status == CustomerStatus.Active || c.Status == CustomerStatus.Inactive)
            .WhereIf(scope is not null, c => scope!.Contains(c.Id))
            .WhereIf(!string.IsNullOrEmpty(segment), c => c.Segment == segment)
            .WhereIf(query.OwnerUserId is not null, c => c.OwnerUserId == query.OwnerUserId)
            .ToListAsync(cancellationToken);
        var ids = customers.Select(c => c.Id).ToList();
        var basis = "Khách hàng đã duyệt (Active/Inactive, không gồm nháp và hồ sơ đã hợp nhất) trong phạm vi quyền báo cáo"
                    + (string.IsNullOrEmpty(segment) ? "" : $", nhóm '{segment}'")
                    + (query.OwnerUserId is null ? "" : $", người phụ trách {query.OwnerUserId}")
                    + ". Mới = lập hồ sơ trong kỳ; duy trì = đang Active, lập trước kỳ và có tương tác trong kỳ.";

        var interactions = await db.Interactions.AsNoTracking()
            .Where(i => ids.Contains(i.CustomerId) && i.OccurredAt >= from && i.OccurredAt < to).ToListAsync(cancellationToken);
        var interacted = interactions.Select(i => i.CustomerId).ToHashSet();
        var opportunities = await db.Opportunities.AsNoTracking().Where(o => ids.Contains(o.CustomerId)).ToListAsync(cancellationToken);
        var open = opportunities.Where(o => o.IsOpen).ToList();
        var closedIds = opportunities.Where(o => !o.IsOpen).Select(o => o.Id).ToList();
        HashSet<Guid> closedInPeriod = closedIds.Count == 0 ? []
            : (await db.ReadAuditAsync("Opportunity", Opportunities.OpportunityHandlers.CloseAction, closedIds, cancellationToken))
            .Where(e => e.OccurredAt >= from && e.OccurredAt < to).Select(e => e.ResourceId).ToHashSet();
        var won = opportunities.Where(o => o.Status == OpportunityStatus.Won && closedInPeriod.Contains(o.Id)).ToList();
        var lost = opportunities.Count(o => o.Status == OpportunityStatus.Lost && closedInPeriod.Contains(o.Id));

        var tasks = await db.CustomerCareTasks.AsNoTracking().Where(t => ids.Contains(t.CustomerId)).ToListAsync(cancellationToken);
        var due = tasks.Where(t => t.DueAt >= from && t.DueAt < to && t.Status != CustomerCareTaskStatus.Cancelled).ToList();
        var resultIds = due.Select(t => t.ResultInteractionId).OfType<Guid>().ToList();
        var results = await db.Interactions.AsNoTracking().Where(i => resultIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.OccurredAt,
            cancellationToken);
        var doneOnTime = due.Count(t => t.Status == CustomerCareTaskStatus.Done && t.ResultInteractionId is { } r && results.TryGetValue(r, out var at)
                                        && at <= t.DueAt);
        var overdue = tasks.Count(t => t.Status == CustomerCareTaskStatus.Open && t.DueAt < now);

        IReadOnlyList<CurrencyAmountDto>? collected = null;
        if (await access.CanSeeFinanceAsync(cancellationToken))
        {
            var totals = new Dictionary<string, decimal>();
            foreach (var partnerId in customers.Select(c => c.PartnerId).Distinct())
                foreach (var receivable in await finance.GetPartnerReceivablesAsync(partnerId, cancellationToken))
                    totals[receivable.CurrencyCode] = totals.GetValueOrDefault(receivable.CurrencyCode) + receivable.SettledAmount;
            collected = totals.OrderBy(t => t.Key).Select(t => new CurrencyAmountDto(t.Key, t.Value)).ToList();
        }

        return new CustomerReportDto(query.From, query.To, now, basis, customers.Count,
            customers.Count(c => c.CreatedAt >= from && c.CreatedAt < to),
            customers.Count(c => c.IsActive),
            customers.Count(c => c.IsActive && c.CreatedAt < from && interacted.Contains(c.Id)),
            open.Count, open.Sum(o => o.ExpectedAmount ?? 0),
            Math.Round(open.Where(o => o.ExpectedAmount is not null && o.Probability is not null).Sum(o => o.ExpectedAmount!.Value * o.Probability!.Value / 100m), 4),
            won.Count, won.Sum(o => o.ExpectedAmount ?? 0), lost,
            open.GroupBy(o => o.Stage).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
            interactions.Count, interactions.GroupBy(i => i.Type.ToString()).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
            due.Count, doneOnTime, overdue, collected, AmountNote, await Care.SurveyStats.ComputeAsync(db, ids, from, to, cancellationToken));
    }
}
