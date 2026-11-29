using System.Diagnostics;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Ghi tên use case, thời gian xử lý và mã lỗi. Không ghi nội dung yêu cầu (có thể chứa dữ liệu nhạy cảm).
/// Tối ưu 2026-11-29: thành công nhanh ghi mức Debug (trước đây Information mỗi lời gọi – nhật ký phình theo số người dùng, kể cả các lời gọi hỏi định kỳ);
/// thành công chậm (≥ 500 ms) ghi Warning để còn theo dõi; thất bại vẫn Warning.
/// </summary>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : Result
{
    private const double SlowMs = 500;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var name = typeof(TRequest).Name;
        var started = Stopwatch.GetTimestamp();
        var response = await next();
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        if (response.IsSuccess && elapsed >= SlowMs)
            logger.LogWarning("{UseCase} thành công nhưng chậm: {ElapsedMs:0} ms", name, elapsed);
        else if (response.IsSuccess)
            logger.LogDebug("{UseCase} thành công trong {ElapsedMs:0} ms", name, elapsed);
        else
            logger.LogWarning("{UseCase} thất bại {ErrorCode} ({ErrorType}) trong {ElapsedMs:0} ms",
                name, response.Error.Code, response.Error.Type, elapsed);

        return response;
    }
}
