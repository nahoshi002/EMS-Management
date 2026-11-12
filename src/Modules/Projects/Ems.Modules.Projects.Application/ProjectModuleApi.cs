using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Projects.Application;

/// <summary>
/// Kiểm tra Project_ID cho FIN (ngân sách), PUR (nhu cầu mua), INV (giữ chỗ vật tư) và Project_Task_ID cho RSK (hành động khắc phục) – trong công ty
/// hiện hành (bộ lọc Company_ID).
/// </summary>
internal sealed class ProjectModuleApi(IProjectsDbContext db) : IProjectModuleApi
{
    public async Task<ProjectInfo?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken = default) =>
        await db.Projects.AsNoTracking().Where(p => p.Id == projectId)
            .Select(p => new ProjectInfo(p.Id, p.Code, p.Name, p.Status.ToString())).FirstOrDefaultAsync(cancellationToken);

    public async Task<ProjectTaskInfo?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var task = await db.ProjectTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId, cancellationToken);
        if (task is null) return null;
        var project = task.ProjectId is { } projectId ? await GetProjectAsync(projectId, cancellationToken) : null;
        return new ProjectTaskInfo(task.Id, task.Name, task.Status.ToString(), project,
            task.Status is not (ProjectTaskStatus.Completed or ProjectTaskStatus.Cancelled));
    }
}
