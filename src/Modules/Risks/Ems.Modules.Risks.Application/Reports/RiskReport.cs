using Ems.SharedKernel.Localization;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Risks.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Risks.Application.Reports;

// API-RSK-06, FR-RSK-003 (rủi ro vượt ngưỡng có quyết định được duyệt), FR-RSK-006, AC15 – chốt 2026-11-12.

/// <summary>Kỳ [From, To] giờ Việt Nam (tính cả ngày To): sự cố theo thời điểm xảy ra; sổ rủi ro và hành động là ảnh chụp hiện tại.</summary>
[RequirePermission(RiskPermissions.ReportRead)]
public sealed record GetRiskReportQuery(DateOnly From, DateOnly To) : IQuery<RiskReportDto>;

internal sealed class GetRiskReportValidator : AbstractValidator<GetRiskReportQuery>
{
    public GetRiskReportValidator() => RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage(_ => Texts.T("To phải không trước From."));
}

internal sealed class RiskReportHandler(IRisksDbContext db, RiskAccess access, IOptions<RiskOptions> riskOptions, TimeProvider clock) : IQueryHandler<GetRiskReportQuery, RiskReportDto>
{
    public async Task<Result<RiskReportDto>> Handle(GetRiskReportQuery query, CancellationToken cancellationToken)
    {
        var from = EmsTime.StartOfLocalDayUtc(query.From);
        var to = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var today = access.Today;

        var risks = await (await access.RisksAsync(db, RiskPermissions.ReportRead, cancellationToken)).AsNoTracking().ToListAsync(cancellationToken);
        var riskIds = risks.Select(r => r.Id).ToList();
        var latest = (await db.RiskAssessments.AsNoTracking().Where(a => riskIds.Contains(a.RiskId)).ToListAsync(cancellationToken))
            .GroupBy(a => a.RiskId).ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.AssessedAt).ThenByDescending(a => a.CreatedAt).First());
        var reviews = (await db.RiskReviews.AsNoTracking().Where(r => riskIds.Contains(r.RiskId)
                                                                       && (r.Status == RiskReviewStatus.Approved || r.Status == RiskReviewStatus.Recorded))
                .ToListAsync(cancellationToken))
            .GroupBy(r => r.RiskId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).First());
        var options = riskOptions.Value;
        RiskSummary Summary(Risk r) => new(r.Id, r.Code, r.Name, r.Status.ToString(), latest.GetValueOrDefault(r.Id)?.ResidualLevel);
        bool AboveThreshold(Risk r) => latest.TryGetValue(r.Id, out var a) && options.Find(a.CriteriaVersion)?.Level(a.ResidualLevel)?.Acceptable == false;

        // FR-RSK-003: vượt ngưỡng mà chưa có quyết định chấp nhận/xử lý được duyệt cho lần đánh giá hiện tại (chưa duyệt, đang chờ duyệt).
        var withoutDecision = risks.Where(r => r.Status is RiskStatus.Identified or RiskStatus.Assessed or RiskStatus.Pending_Decision && AboveThreshold(r))
            .OrderBy(r => r.Code).Select(Summary).ToList();
        var reviewsDue = risks.Where(r => r.Status == RiskStatus.Monitoring && reviews.TryGetValue(r.Id, out var v) && v.NextReviewDate <= query.To)
            .OrderBy(r => r.Code).Select(Summary).ToList();

        var incidents = await (await access.IncidentsAsync(db, RiskPermissions.ReportRead, cancellationToken)).AsNoTracking()
            .Where(i => i.OccurredAt >= from && i.OccurredAt < to).ToListAsync(cancellationToken);
        var actions = await (await access.ActionsAsync(db, RiskPermissions.ReportRead, cancellationToken)).AsNoTracking().ToListAsync(cancellationToken);
        var actionIds = actions.Where(a => a.Status != CorrectiveActionStatus.Cancelled).Select(a => a.Id).ToList();
        var costs = (await db.CorrectiveActionDetails.AsNoTracking().Where(d => actionIds.Contains(d.CorrectiveActionId) && d.CurrencyCode != null)
                .ToListAsync(cancellationToken))
            .GroupBy(d => d.CurrencyCode!).OrderBy(g => g.Key)
            .Select(g => new RiskCostDto(g.Key, g.Sum(d => d.EstimatedCost ?? 0), g.Sum(d => d.ActualCost ?? 0))).ToList();

        static IReadOnlyList<RiskCountDto> Count(IEnumerable<string> keys) =>
            keys.GroupBy(k => k).OrderBy(g => g.Key).Select(g => new RiskCountDto(g.Key, g.Count())).ToList();

        var basis = "Sổ rủi ro và hành động: ảnh chụp hiện tại trong phạm vi quyền báo cáo; mức theo lần đánh giá gần nhất (phiên bản tiêu chí đã dùng). "
                    + "Sự cố: xảy ra trong kỳ. Chi phí cộng theo từng tiền tệ, không quy đổi, không gồm hành động đã hủy.";
        return new RiskReportDto(query.From, query.To, clock.GetUtcNow(), basis,
            Count(risks.Select(r => r.Status.ToString())),
            Count(risks.Where(r => r.Status != RiskStatus.Closed).Select(r => latest.GetValueOrDefault(r.Id)?.ResidualLevel ?? "Chưa đánh giá")),
            withoutDecision, reviewsDue, incidents.Count, Count(incidents.Select(i => i.Status.ToString())),
            actions.Count(a => a.Status is CorrectiveActionStatus.Open or CorrectiveActionStatus.In_Progress),
            actions.Count(a => a.IsOverdue(today)),
            actions.Count(a => a.Status == CorrectiveActionStatus.Completed),
            actions.Count(a => a.Status == CorrectiveActionStatus.Closed),
            costs);
    }
}
