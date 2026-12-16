using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Organization.Application;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Infrastructure.Endpoints;
using Ems.Modules.Organization.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Organization.Infrastructure;

/// <summary>ORG · Cơ cấu tổ chức (schema Organization).</summary>
public sealed class OrganizationModule : IModule
{
    public string Code => "ORG";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<OrganizationDbContext>(configuration, OrganizationDbContext.SchemaName);
        services.AddDataCorrection<OrganizationDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<IOrganizationDbContext>(sp => sp.GetRequiredService<OrganizationDbContext>());
        services.AddOrganizationApplication();
        services.AddScoped<OrganizationBootstrapper>();
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, OrganizationChangeJob>(); // C4: áp phương án tới ngày hiệu lực
    }

    public void MapEndpoints(IEndpointRouteBuilder api) => OrganizationEndpoints.Map(api);
}
