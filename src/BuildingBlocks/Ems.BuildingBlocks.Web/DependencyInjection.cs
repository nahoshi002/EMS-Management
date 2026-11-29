using System.Text.Json.Serialization;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Web.Correlation;
using Ems.BuildingBlocks.Web.Errors;
using Ems.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.BuildingBlocks.Web;

public static class DependencyInjection
{
    /// <summary>Gọi trước AddEmsInfrastructureCore để ICurrentUser/ICorrelationContext lấy từ HTTP.</summary>
    public static IServiceCollection AddEmsWebCore(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, EarlyPermissionHandler>();
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        // JSON camelCase (mặc định Web), enum dạng chuỗi (conventions.md).
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            o.SerializerOptions.Converters.Add(new Http.StrictDateTimeOffsetConverter()); // NFR-TIME-001: thời điểm phải có múi giờ
        });
        return services;
    }

    public static WebApplication UseEmsWebCore(this WebApplication app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<Http.RequestLanguageMiddleware>();
        app.UseExceptionHandler();
        return app;
    }
}
