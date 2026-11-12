using System.Collections.Concurrent;
using System.Reflection;
using Ems.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.BuildingBlocks.Application.Messaging;

/// <summary>
/// Bộ điều phối CQRS gọn nhẹ (thay MediatR – từ v13 là giấy phép thương mại).
/// Tìm handler theo kiểu yêu cầu, bọc các <see cref="IPipelineBehavior{TRequest,TResponse}"/> theo thứ tự đăng ký.
/// </summary>
public sealed class Sender(IServiceProvider serviceProvider) : ISender
{
    private static readonly ConcurrentDictionary<Type, object> Wrappers = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        where TResponse : Result
    {
        ArgumentNullException.ThrowIfNull(request);
        var wrapper = (RequestHandlerWrapper<TResponse>)Wrappers.GetOrAdd(
            request.GetType(),
            static (requestType, responseType) => Activator.CreateInstance(
                typeof(RequestHandlerWrapper<,>).MakeGenericType(requestType, responseType))!,
            typeof(TResponse));
        return wrapper.Handle(request, serviceProvider, cancellationToken);
    }
}

internal abstract class RequestHandlerWrapper<TResponse> where TResponse : Result
{
    public abstract Task<TResponse> Handle(object request, IServiceProvider services, CancellationToken cancellationToken);
}

internal sealed class RequestHandlerWrapper<TRequest, TResponse> : RequestHandlerWrapper<TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : Result
{
    public override Task<TResponse> Handle(object request, IServiceProvider services, CancellationToken cancellationToken)
    {
        var typed = (TRequest)request;
        var handler = services.GetService<IRequestHandler<TRequest, TResponse>>()
            ?? throw new InvalidOperationException($"Chưa đăng ký handler cho {typeof(TRequest).Name}.");

        RequestHandlerDelegate<TResponse> next = () => handler.Handle(typed, cancellationToken);

        // Behavior đăng ký trước nằm ngoài cùng.
        foreach (var behavior in services.GetServices<IPipelineBehavior<TRequest, TResponse>>().Reverse())
        {
            var inner = next;
            next = () => behavior.Handle(typed, inner, cancellationToken);
        }

        return next();
    }
}

/// <summary>Tạo <see cref="Result"/> hoặc <see cref="Result{T}"/> thất bại khi chỉ biết kiểu generic.</summary>
public static class ResultFactory
{
    private static readonly ConcurrentDictionary<Type, MethodInfo> FailureMethods = new();

    public static TResponse Failure<TResponse>(Error error) where TResponse : Result
    {
        if (typeof(TResponse) == typeof(Result)) return (TResponse)Result.Failure(error);

        var method = FailureMethods.GetOrAdd(typeof(TResponse), static type =>
            type.GetMethod(nameof(Result.Failure),
                BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, [typeof(Error)])
            ?? throw new InvalidOperationException($"{type.Name} không có Failure(Error)."));

        return (TResponse)method.Invoke(null, [error])!;
    }
}
