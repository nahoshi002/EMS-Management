using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Application.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Finance.Application;

/// <summary>Hồ sơ FIN làm nguồn liên kết đa loại (SYS Workflow_Instance): ngân sách theo quyền đọc ngân sách, đề nghị theo quyền đọc đề nghị.</summary>
internal sealed class FinanceResourceAccess(string type, string permission, Func<IFinanceDbContext, Guid, Task<bool>> exists, IFinanceDbContext db,
    IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => exists(db, resourceId);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(permission, cancellationToken) && await exists(db, resourceId);
}

public static class DependencyInjection
{
    public static IServiceCollection AddFinanceApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, FinanceDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<FinAccess>();
        services.AddScoped<BudgetLedger>();
        services.AddScoped<Ems.Modules.Finance.Contracts.IFinanceModuleApi, FinanceModuleApi>();

        services.AddScoped<BudgetWorkflow>();
        services.AddScoped<FinanceRequestWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<BudgetWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<BudgetWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<FinanceRequestWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<FinanceRequestWorkflow>());

        AddAccess(services, BudgetWorkflow.Type, FinancePermissions.BudgetRead, (db, id) => db.Budgets.AnyAsync(b => b.Id == id));
        AddAccess(services, FinanceRequestWorkflow.Type, FinancePermissions.RequestRead, (db, id) => db.FinanceRequests.AnyAsync(r => r.Id == id));
        return services;
    }

    private static void AddAccess(IServiceCollection services, string type, string permission, Func<IFinanceDbContext, Guid, Task<bool>> exists) =>
        services.AddScoped<IResourceAccessProvider>(sp =>
            new FinanceResourceAccess(type, permission, exists, sp.GetRequiredService<IFinanceDbContext>(), sp.GetRequiredService<IPermissionService>()));
}
