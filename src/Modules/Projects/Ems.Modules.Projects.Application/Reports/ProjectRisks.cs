using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Risks.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Projects.Application.Reports;

/// <summary>
/// WF10 bước 3 "cập nhật rủi ro", FR-PRJ-006 (liên kết rủi ro), FR-RSK-001 – chốt 2026-11-12: rủi ro gắn dự án (Risk_Link) và hành động khắc phục
/// giao thành công việc của dự án, đọc qua Contracts RSK.
/// </summary>
[RequirePermission(ProjectPermissions.ProjectRead)]
public sealed record GetProjectRisksQuery(Guid ProjectId) : IQuery<ProjectRiskSummary>;

internal sealed class GetProjectRisksHandler(IProjectsDbContext db, ProjectAccess access, IRiskModuleApi risks)
    : IQueryHandler<GetProjectRisksQuery, ProjectRiskSummary>
{
    public async Task<Result<ProjectRiskSummary>> Handle(GetProjectRisksQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == query.ProjectId, cancellationToken)
            || !await access.CanAccessAsync(db, ProjectPermissions.ProjectRead, query.ProjectId, cancellationToken))
            return CommonErrors.NotFound(nameof(Project));
        var tasks = await db.ProjectTasks.AsNoTracking().Where(t => t.ProjectId == query.ProjectId).Select(t => t.Id).ToListAsync(cancellationToken);
        return await risks.GetProjectRisksAsync(query.ProjectId, tasks, cancellationToken);
    }
}
