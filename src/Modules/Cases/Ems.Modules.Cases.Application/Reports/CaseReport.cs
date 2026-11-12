using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Cases.Application.Reports;

// FR-CASE-008 (thời gian, quá hạn, nguyên nhân, mức hài lòng; phân biệt chờ khách hàng với quá hạn do đơn vị – UAT-122), API-CASE-06.

/// <summary>Kỳ [From, To] (giờ Việt Nam, tính cả ngày To) theo thời điểm tiếp nhận (sự kiện Started); hồ sơ không SLA tính theo ngày lập.</summary>
[RequirePermission(CasePermissions.ReportRead)]
public sealed record GetCaseReportQuery(DateOnly From, DateOnly To, string? Type) : IQuery<CaseReportDto>;

internal sealed class GetCaseReportValidator : AbstractValidator<GetCaseReportQuery>
{
    public GetCaseReportValidator() => RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("To phải không trước From.");
}

internal sealed class CaseReportHandler(ICasesDbContext db, CaseAccess access, SlaService sla, TimeProvider clock) : IQueryHandler<GetCaseReportQuery, CaseReportDto>
{
    public async Task<Result<CaseReportDto>> Handle(GetCaseReportQuery query, CancellationToken cancellationToken)
    {
        var from = EmsTime.StartOfLocalDayUtc(query.From);
        var to = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var type = query.Type?.Trim();
        var visible = await access.VisibleAsync(db, CasePermissions.ReportRead, cancellationToken);
        var started = db.SLAEvents.Where(e => e.Type == SLAEventType.Started).GroupBy(e => e.CaseId)
            .Select(g => new { CaseId = g.Key, At = g.Min(e => e.OccurredAt) });
        var cases = await visible.AsNoTracking().Where(c => c.Status != CaseStatus.Draft)
            .Where(c => string.IsNullOrEmpty(type) || c.Type == type).ToListAsync(cancellationToken);
        var startedAt = await started.ToDictionaryAsync(s => s.CaseId, s => s.At, cancellationToken);
        var inPeriod = cases.Where(c =>
        {
            var at = startedAt.TryGetValue(c.Id, out var s) ? s : c.CreatedAt;
            return at >= from && at < to;
        }).ToList();
        var ids = inPeriod.Select(c => c.Id).ToList();
        var figures = await sla.ComputeAsync(ids, cancellationToken);
        var activities = await db.CaseActivities.AsNoTracking()
            .Where(a => ids.Contains(a.CaseId) && (a.Type == CaseActivityType.Response || a.Type == CaseActivityType.Reopen)).ToListAsync(cancellationToken);
        // Nguyên nhân (bên xử lý) và mức hài lòng (người gửi) có thể ghi ở hai lần khác nhau: lấy giá trị mới nhất của từng loại theo hồ sơ.
        var feedbackRows = await db.CaseFeedbacks.AsNoTracking().Where(f => ids.Contains(f.CaseId)).ToListAsync(cancellationToken);
        var feedback = feedbackRows.GroupBy(f => f.CaseId).Select(g => new
        {
            CauseCategory = g.Where(f => f.CauseCategory is not null).OrderByDescending(f => f.CreatedAt).Select(f => f.CauseCategory).FirstOrDefault(),
            Satisfaction = g.Where(f => f.Satisfaction is not null).OrderByDescending(f => f.CreatedAt).Select(f => f.Satisfaction).FirstOrDefault(),
        }).ToList();

        var withSla = figures.Values.Select(v => v.Figures).ToList();
        var responded = withSla.Where(f => f.ResponseMinutes is not null).ToList();
        var resolved = withSla.Where(f => f.ResolutionMinutes is not null).ToList();
        var satisfactions = feedback.Where(f => f.Satisfaction is not null).Select(f => f.Satisfaction!.Value).ToList();
        static IReadOnlyList<CaseCountDto> Count(IEnumerable<string> keys) =>
            keys.GroupBy(k => k).OrderBy(g => g.Key).Select(g => new CaseCountDto(g.Key, g.Count())).ToList();

        var basis = "Hồ sơ đã tiếp nhận trong kỳ (theo thời điểm bắt đầu SLA; hồ sơ không có chính sách theo ngày lập) trong phạm vi quyền báo cáo"
                    + (string.IsNullOrEmpty(type) ? "" : $", loại '{type}'")
                    + ". Phút tính theo lịch làm việc của chính sách. Quá hạn do đơn vị = phút SLA chạy vượt thời hạn; chờ người gửi = phút SLA dừng hợp lệ.";
        return new CaseReportDto(query.From, query.To, clock.GetUtcNow(), basis, inPeriod.Count, inPeriod.Count(c => c.Status == CaseStatus.Closed),
            activities.Where(a => a.Type == CaseActivityType.Reopen).Select(a => a.CaseId).Distinct().Count(),
            Count(inPeriod.Select(c => c.Type)), Count(inPeriod.Select(c => c.Priority)), Count(inPeriod.Select(c => c.Status.ToString())),
            responded.Count == 0 ? null : Math.Round(responded.Average(f => f.ResponseMinutes!.Value), 1),
            resolved.Count == 0 ? null : Math.Round(resolved.Average(f => f.ResolutionMinutes!.Value), 1),
            withSla.Count(f => f.ResponseBreached), withSla.Count(f => f.ResolutionBreached),
            withSla.Sum(f => f.PausedMinutes), withSla.Count(f => f.PausedMinutes > 0),
            withSla.Count(f => f.ResolutionMinutes is null && f.ResolutionBreached),
            Count(feedback.Where(f => f.CauseCategory is not null).Select(f => f.CauseCategory!)),
            satisfactions.Count == 0 ? null : Math.Round(satisfactions.Average(), 2),
            Count(satisfactions.Select(s => s.ToString())),
            inPeriod.Count(c => c.SLAPolicyId is null));
    }
}
