using Ems.Modules.Risks.Application.Actions;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Risks.Domain;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Risks.Application;

/// <summary>Cổng RSK cho CASE (sự cố/hành động của hồ sơ – AC07) và PRJ (rủi ro, hành động của dự án – WF10). Trong công ty hiện hành.</summary>
internal sealed class RiskModuleApi(IRisksDbContext db, TimeProvider clock) : IRiskModuleApi
{
    public async Task<IReadOnlyList<CaseIncidentSummary>> GetCaseIncidentsAsync(Guid caseId, CancellationToken cancellationToken = default)
    {
        var incidents = await db.Incidents.AsNoTracking().Where(i => i.CaseId == caseId).OrderBy(i => i.OccurredAt).ToListAsync(cancellationToken);
        if (incidents.Count == 0) return [];
        var ids = incidents.Select(i => i.Id).ToList();
        var actions = await ActionSummaries.ForAsync(db, db.CorrectiveActions.Where(a => a.IncidentId != null && ids.Contains(a.IncidentId.Value)),
            clock.GetLocalToday(), cancellationToken);
        return incidents.Select(i => new CaseIncidentSummary(i.Id, i.Status.ToString(), i.OccurredAt,
            actions.Where(a => a.IncidentId == i.Id).ToList())).ToList();
    }

    public async Task<ProjectRiskSummary> GetProjectRisksAsync(Guid projectId, IReadOnlyCollection<Guid> projectTaskIds,
        CancellationToken cancellationToken = default)
    {
        var linked = db.RiskLinks.Where(l => l.SourceType == "Project" && l.SourceId == projectId && l.Status == RiskLinkStatus.Active).Select(l => l.RiskId);
        var risks = await db.Risks.AsNoTracking().Where(r => linked.Contains(r.Id)).OrderBy(r => r.Code).ToListAsync(cancellationToken);
        var riskIds = risks.Select(r => r.Id).ToList();
        var levels = (await db.RiskAssessments.AsNoTracking().Where(a => riskIds.Contains(a.RiskId)).ToListAsync(cancellationToken))
            .GroupBy(a => a.RiskId).ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.AssessedAt).ThenByDescending(a => a.CreatedAt).First().ResidualLevel);
        var tasks = projectTaskIds.ToList();
        var actions = await ActionSummaries.ForAsync(db, db.CorrectiveActions.Where(a => a.ProjectTaskId != null && tasks.Contains(a.ProjectTaskId.Value)),
            clock.GetLocalToday(), cancellationToken);
        return new ProjectRiskSummary(risks.Select(r => new RiskSummary(r.Id, r.Code, r.Name, r.Status.ToString(), levels.GetValueOrDefault(r.Id))).ToList(),
            actions);
    }
}
