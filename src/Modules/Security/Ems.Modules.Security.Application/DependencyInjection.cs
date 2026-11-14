using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Services;
using Ems.Modules.Security.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Security.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddSecurityApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, SecurityDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<ISecurityModuleApi, SecurityModuleApi>();
        return services;
    }
}
