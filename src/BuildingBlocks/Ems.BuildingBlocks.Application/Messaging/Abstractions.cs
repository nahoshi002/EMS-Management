using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Messaging;

/// <summary>Yêu cầu gửi qua <see cref="ISender"/>. Mọi phản hồi là <see cref="Result"/>.</summary>
public interface IRequest<TResponse> where TResponse : Result;

/// <summary>Lệnh ghi không trả dữ liệu. Một lệnh = một transaction (một lần SaveChanges).</summary>
public interface ICommand : IRequest<Result>;

/// <summary>Lệnh ghi trả dữ liệu.</summary>
public interface ICommand<TResponse> : IRequest<Result<TResponse>>;

/// <summary>Truy vấn chỉ đọc.</summary>
public interface IQuery<TResponse> : IRequest<Result<TResponse>>;

public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : Result
{
    Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

public interface ICommandHandler<in TCommand> : IRequestHandler<TCommand, Result>
    where TCommand : ICommand;

public interface ICommandHandler<in TCommand, TResponse> : IRequestHandler<TCommand, Result<TResponse>>
    where TCommand : ICommand<TResponse>;

public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, Result<TResponse>>
    where TQuery : IQuery<TResponse>;

public delegate Task<TResponse> RequestHandlerDelegate<TResponse>();

/// <summary>Bước trong pipeline (ghi log, đổi exception, kiểm tra quyền, kiểm tra dữ liệu…).</summary>
public interface IPipelineBehavior<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : Result
{
    Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken);
}

/// <summary>Điểm vào duy nhất để gọi use case từ endpoint hoặc từ phân hệ khác.</summary>
public interface ISender
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        where TResponse : Result;
}
