using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Instances;

/// <summary>
/// "Đang chờ ai" của một hồ sơ (2026-11-28): quy trình gần nhất của hồ sơ, các bước theo thứ tự và TÊN người được giao.
/// Ai xem được hồ sơ (theo <see cref="IResourceAccessProvider"/> của phân hệ) thì xem được; người trình và người được giao luôn xem được.
/// Hồ sơ chưa trình lần nào → <see cref="WorkflowProgressResult.Current"/> = null.
/// </summary>
[AllowAuthenticated]
public sealed record GetWorkflowProgressQuery(string ResourceType, Guid ResourceId) : IQuery<WorkflowProgressResult>;

public sealed record WorkflowProgressResult(WorkflowProgressDto? Current);

/// <param name="ApproversMissing">Đã trình nhưng chưa xác định được người duyệt (FR-SYS-004) – cần quản trị bổ sung cấu hình.</param>
public sealed record WorkflowProgressDto(Guid InstanceId, string Status, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string? SubmittedBy,
    bool ApproversMissing, IReadOnlyList<WorkflowProgressStepDto> Steps);

/// <param name="State">Done / Current / Upcoming / Cancelled.</param>
public sealed record WorkflowProgressStepDto(string Code, string? Name, int Order, string State, IReadOnlyList<WorkflowProgressAssigneeDto> Assignees);

public sealed record WorkflowProgressAssigneeDto(string Name, string Status, string? Decision, DateTimeOffset? DecidedAt);

public static class WorkflowStepStates
{
    public const string Done = "Done";
    public const string Current = "Current";
    public const string Upcoming = "Upcoming";
    public const string Cancelled = "Cancelled";

    /// <summary>Trạng thái bước từ các việc của bước: một người quyết là xong bước (NV-02), các việc còn lại bị hủy.</summary>
    public static string Of(IReadOnlyCollection<WorkflowTaskStatus> tasks) =>
        tasks.Any(t => t == WorkflowTaskStatus.Completed) ? Done
        : tasks.Any(t => t == WorkflowTaskStatus.Pending) ? Current
        : tasks.Any(t => t == WorkflowTaskStatus.Waiting) ? Upcoming
        : Cancelled;
}

internal sealed class WorkflowProgressHandler(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    IEnumerable<IResourceAccessProvider> resourceAccess,
    IHumanResourceModuleApi humanResource) : IQueryHandler<GetWorkflowProgressQuery, WorkflowProgressResult>
{
    public async Task<Result<WorkflowProgressResult>> Handle(GetWorkflowProgressQuery query, CancellationToken cancellationToken)
    {
        var resourceType = query.ResourceType.Trim();
        var instance = await db.WorkflowInstances.AsNoTracking()
            .Where(i => i.ResourceType == resourceType && i.ResourceId == query.ResourceId)
            .OrderByDescending(i => i.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var tasks = instance is null
            ? []
            : await db.WorkflowTasks.AsNoTracking().Where(t => t.WorkflowInstanceId == instance.Id).OrderBy(t => t.CreatedAt).ToListAsync(cancellationToken);

        var involved = instance is not null
            && (instance.CreatedByUserId == currentUser.UserId || tasks.Any(t => t.AssignedUserId == currentUser.UserId));
        if (!involved)
        {
            var reader = resourceAccess.FirstOrDefault(r => r.ResourceType == resourceType);
            if (reader is null || !await reader.CanReadAsync(query.ResourceId, cancellationToken))
                return CommonErrors.NotFound(resourceType);
        }
        if (instance is null) return new WorkflowProgressResult(null);

        WorkflowPlan? plan = null;
        var version = await db.WorkflowVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == instance.WorkflowVersionId, cancellationToken);
        try
        {
            plan = version?.GetPlan();
        }
        catch (Exception)
        {
            // Phiên bản cũ không đọc được: vẫn hiện bước theo mã.
        }

        var userIds = tasks.Select(t => t.AssignedUserId).Append(instance.CreatedByUserId ?? Guid.Empty).Where(u => u != Guid.Empty).Distinct().ToList();
        var names = await humanResource.GetUserDisplayNamesAsync(userIds, cancellationToken);
        string NameOf(Guid id) => names.TryGetValue(id, out var n) ? n.Name : "—";

        var steps = tasks.GroupBy(t => t.StepCode)
            .Select(g =>
            {
                var step = plan?.Find(g.Key);
                return new WorkflowProgressStepDto(g.Key, step?.Name, step?.Order ?? 0, WorkflowStepStates.Of(g.Select(t => t.Status).ToList()),
                    g.Select(t => new WorkflowProgressAssigneeDto(NameOf(t.AssignedUserId), t.Status.ToString(), t.Decision?.ToString(), t.DecidedAt)).ToList());
            })
            .OrderBy(s => s.Order).ThenBy(s => s.Code).ToList();

        return new WorkflowProgressResult(new WorkflowProgressDto(instance.Id, instance.Status.ToString(), instance.CreatedAt, instance.UpdatedAt,
            instance.CreatedByUserId is { } by ? NameOf(by) : null,
            instance.Status == WorkflowInstanceStatus.Submitted && tasks.Count == 0, steps));
    }
}
