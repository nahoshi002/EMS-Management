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
        services.AddSingleton<Services.PermissionDirectory>();
        services.AddScoped<Services.GrantResolver>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<ISecurityModuleApi, SecurityModuleApi>();
        services.AddScoped<Credentials.PasswordSignInService>(); // KT-01
        return services;
    }
}
