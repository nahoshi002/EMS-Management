using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.BuildingBlocks.Web.Modules;

/// <summary>
/// Một phân hệ tự đăng ký dịch vụ và endpoint. Host chỉ cần liệt kê các module; khi tách một phân hệ
/// thành dịch vụ riêng, host mới chỉ việc nạp đúng module đó.
/// </summary>
public interface IModule
{
    /// <summary>Mã phân hệ (ORG, IAM…).</summary>
    string Code { get; }

    void AddServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>Nhận nhóm route <c>/api/v1</c> đã yêu cầu xác thực.</summary>
    void MapEndpoints(IEndpointRouteBuilder api);
}

public static class ModuleExtensions
{
    public const string ApiPrefix = "/api/v1";

    public static IServiceCollection AddModules(this IServiceCollection services, IConfiguration configuration, params IModule[] modules)
    {
        foreach (var module in modules) module.AddServices(services, configuration);
        services.AddSingleton<IReadOnlyList<IModule>>(modules);
        return services;
    }

    public static WebApplication MapModules(this WebApplication app)
    {
        var api = app.MapGroup(ApiPrefix).RequireAuthorization();
        foreach (var module in app.Services.GetRequiredService<IReadOnlyList<IModule>>()) module.MapEndpoints(api);
        return app;
    }

    /// <summary>Nhóm route cho một tài nguyên, vd <c>/api/v1/Department</c> (tài liệu 03 mục 4).</summary>
    public static RouteGroupBuilder MapResource(this IEndpointRouteBuilder api, string resource, string moduleCode) =>
        api.MapGroup($"/{resource}").WithTags($"{moduleCode} · {resource}");
}
