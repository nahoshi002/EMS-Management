using System.Reflection;
using Ems.BuildingBlocks.Application.Behaviors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ems.BuildingBlocks.Application;

public static class DependencyInjection
{
    /// <summary>Đăng ký bộ điều phối và pipeline. Thứ tự: Logging → ExceptionMapping → Authorization → Validation → Handler.</summary>
    public static IServiceCollection AddEmsApplicationCore(this IServiceCollection services)
    {
        services.TryAddScoped<ISender, Sender>();
        services.TryAddScoped<Security.IScopeDenials, Security.ScopeDenials>(); // LN-C17: một yêu cầu ghi tối đa một lượt "ngoài phạm vi"
        services.TryAddEnumerable(ServiceDescriptor.Scoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>)));
        services.TryAddEnumerable(ServiceDescriptor.Scoped(typeof(IPipelineBehavior<,>), typeof(ExceptionMappingBehavior<,>)));
        services.TryAddEnumerable(ServiceDescriptor.Scoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>)));
        services.TryAddEnumerable(ServiceDescriptor.Scoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>)));
        return services;
    }

    /// <summary>Quét assembly Application của một phân hệ: handler, validator, định nghĩa quyền.</summary>
    public static IServiceCollection AddModuleApplication(this IServiceCollection services, Assembly assembly)
    {
        foreach (var type in assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false }))
        {
            foreach (var contract in type.GetInterfaces()
                         .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)))
            {
                services.TryAddScoped(contract, type);
            }

            if (typeof(IPermissionDefinitionProvider).IsAssignableFrom(type))
                services.TryAddEnumerable(ServiceDescriptor.Singleton(typeof(IPermissionDefinitionProvider), type));
        }

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped, includeInternalTypes: true);
        return services;
    }
}
