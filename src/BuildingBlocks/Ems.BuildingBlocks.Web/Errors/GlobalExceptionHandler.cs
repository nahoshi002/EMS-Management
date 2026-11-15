using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Web.Errors;

/// <summary>Lưới an toàn cho exception lọt khỏi pipeline: trả ProblemDetails, không lộ chi tiết nội bộ.</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var error = exception switch
        {
            DomainException domain => domain.Error,
            DbUpdateConcurrencyException => CommonErrors.VersionMismatch,
            UniqueConstraintViolationException unique => LogDuplicate(unique),
            BadHttpRequestException => Error.Validation("BAD_REQUEST", "Yêu cầu không đúng định dạng."),
            _ => null,
        };

        if (error is null)
        {
            logger.LogError(exception, "Lỗi chưa xử lý tại {Path}", httpContext.Request.Path);
            error = Error.Failure("INTERNAL_ERROR", "Đã xảy ra lỗi hệ thống. Vui lòng báo quản trị kèm mã tương quan.");
        }

        var problem = ProblemFactory.Create(httpContext, error);
        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json", cancellationToken);
        return true;
    }

    private Error LogDuplicate(UniqueConstraintViolationException exception)
    {
        logger.LogInformation("Trùng khóa duy nhất {Constraint}", exception.ConstraintName);
        return CommonErrors.DuplicateKey(exception.ConstraintName);
    }
}
