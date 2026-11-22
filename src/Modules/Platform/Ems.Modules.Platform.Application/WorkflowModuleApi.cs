using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Platform.Application;

/// <summary>Phân hệ sở hữu hồ sơ trình duyệt qua đây (vd API-DOC-05); quyền "trình" do phân hệ đó kiểm tra.</summary>
internal sealed class WorkflowModuleApi(IPlatformDbContext db, WorkflowSubmission submission) : IWorkflowModuleApi
{
    public async Task<Result<WorkflowInstanceDto>> SubmitAsync(string resourceType, Guid resourceId, CancellationToken cancellationToken = default)
    {
        var created = await submission.CreateDraftAsync(resourceType, resourceId, cancellationToken);
        if (created.IsFailure) return created.Error;

        var submitted = await submission.SubmitAsync(created.Value, cancellationToken);
        if (submitted.IsFailure) return submitted.Error;
        await db.SaveChangesAsync(cancellationToken);
        return created.Value.ToDto();
    }

    public async Task<IReadOnlySet<Guid>> GetPendingResourceIdsAsync(string resourceType, IReadOnlyCollection<Guid>? resourceIds,
        CancellationToken cancellationToken = default)
    {
        if (resourceIds is { Count: 0 }) return new HashSet<Guid>();
        var query = db.WorkflowInstances.AsNoTracking().Where(i => i.ResourceType == resourceType
            && (i.Status == WorkflowInstanceStatus.Submitted || i.Status == WorkflowInstanceStatus.In_Review));
        if (resourceIds is not null) query = query.Where(i => resourceIds.Contains(i.ResourceId));
        return (await query.Select(i => i.ResourceId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
    }
}

/// <summary>
/// Chuyển kết quả quy trình (sự kiện <see cref="WorkflowInstanceCompleted"/>) cho phân hệ sở hữu hồ sơ.
/// Gọi từ bộ xử lý Outbox trong Worker; loại hồ sơ chưa có bộ áp kết quả thì bỏ qua.
/// </summary>
public sealed class WorkflowOutcomeDispatcher(IEnumerable<IWorkflowOutcomeHandler> handlers, ILogger<WorkflowOutcomeDispatcher> logger)
{
    public async Task DispatchAsync(Guid instanceId, WorkflowInstanceCompleted completed, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<WorkflowOutcome>(completed.Outcome, out var outcome))
        {
            logger.LogError("Kết quả quy trình không hợp lệ {Outcome} ({InstanceId}).", completed.Outcome, instanceId);
            return;
        }

        var handler = handlers.FirstOrDefault(h => h.ResourceType == completed.ResourceType);
        if (handler is null)
        {
            logger.LogInformation("Không có bộ áp kết quả cho loại hồ sơ {ResourceType}; bỏ qua {InstanceId}.", completed.ResourceType, instanceId);
            return;
        }

        await handler.ApplyAsync(new WorkflowCompletion(instanceId, completed.ResourceType, completed.ResourceId,
            completed.ResourceVersion, outcome), cancellationToken);
    }
}

/// <summary>
/// Quy trình (Workflow_Definition) làm nguồn liên kết đa loại – RSK gắn rủi ro với quy trình (FR-RSK-001). Xem theo quyền SYS.WorkflowDefinition.Read.
/// </summary>
internal sealed class WorkflowDefinitionResourceAccess(IPlatformDbContext db, Ems.BuildingBlocks.Application.Security.IPermissionService permissions)
    : Ems.BuildingBlocks.Application.Security.IResourceAccessProvider
{
    public const string Type = "Workflow_Definition";

    public string ResourceType => Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(db.WorkflowDefinitions, d => d.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(PlatformPermissions.Definition.Read, cancellationToken) && await ExistsAsync(resourceId, cancellationToken);
}

public static class DependencyInjection
{
    public static IServiceCollection AddPlatformApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, PlatformDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<WorkflowSubmission>();
        services.AddScoped<Instances.InstanceAccess>();
        services.AddScoped<IWorkflowModuleApi, WorkflowModuleApi>();
        services.AddScoped<WorkflowOutcomeDispatcher>();
        services.AddScoped<Ems.BuildingBlocks.Application.Security.IResourceAccessProvider, WorkflowDefinitionResourceAccess>();
        services.AddScoped<Imports.ImportFileReader>();
        services.AddScoped<Imports.ImportAccess>();
        services.AddOptions<Imports.ImportOptions>();
        services.AddOptions<Exports.ExportOptions>();
        services.AddScoped<IIntegrationLedger, Integration.IntegrationLedger>();
        return services;
    }
}
