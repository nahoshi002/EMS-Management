using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Organization.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Organization.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddOrganizationApplication(this IServiceCollection services)
    {
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<IOrganizationModuleApi, OrganizationModuleApi>();
        services.AddScoped<IWorkflowResourceProvider, Departments.DepartmentWorkflowResource>();
        services.AddScoped<IWorkflowOutcomeHandler, Departments.DepartmentWorkflowOutcome>();
        services.AddScoped<IResourceAccessProvider, Departments.DepartmentResourceAccess>();
        services.AddScoped<BuildingBlocks.Application.Exports.IExportHandler, DepartmentExportHandler>();
        services.AddScoped<BuildingBlocks.Application.Exports.IExportHandler, PositionExportHandler>();
        return services;
    }
}
