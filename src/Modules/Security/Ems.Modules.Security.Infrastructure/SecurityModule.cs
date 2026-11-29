using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Security.Application;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Infrastructure.Endpoints;
using Ems.Modules.Security.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Security.Infrastructure;

/// <summary>IAM · Người dùng và phân quyền (schema Security).</summary>
public sealed class SecurityModule : IModule
{
    public string Code => "IAM";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<SecurityDbContext>(configuration, SecurityDbContext.SchemaName);
        services.AddDataCorrection<SecurityDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<ISecurityDbContext>(sp => sp.GetRequiredService<SecurityDbContext>());
        services.AddSecurityApplication();
        services.AddOptions<Application.Services.PermissionCacheOptions>().Bind(configuration.GetSection(Application.Services.PermissionCacheOptions.SectionName));
        services.AddScoped<SecurityBootstrapper>();
        services.AddSingleton<Application.Credentials.IPasswordHasher, Auth.AspNetPasswordHasher>(); // KT-01, cả API và Worker
    }

    public void MapEndpoints(IEndpointRouteBuilder api) => SecurityEndpoints.Map(api);
}
