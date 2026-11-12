using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Đổi exception dự kiến thành <see cref="Result"/> thất bại:
/// DomainException → lỗi của entity; xung đột Row_Version → 412; trùng unique index → 409.
/// </summary>
public sealed class ExceptionMappingBehavior<TRequest, TResponse>(ILogger<ExceptionMappingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        try
        {
            return await next();
        }
        catch (DomainException ex)
        {
            return ResultFactory.Failure<TResponse>(ex.Error);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ResultFactory.Failure<TResponse>(CommonErrors.VersionMismatch);
        }
        catch (UniqueConstraintViolationException ex)
        {
            logger.LogInformation("Trùng khóa duy nhất {Constraint} khi xử lý {UseCase}", ex.ConstraintName, typeof(TRequest).Name);
            return ResultFactory.Failure<TResponse>(CommonErrors.DuplicateKey(ex.ConstraintName));
        }
    }
}
