using System.Diagnostics;
using Ems.BuildingBlocks.Application.Security;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>
/// Lỗi theo ProblemDetails (RFC 9457) kèm phần mở rộng của tài liệu 03:
/// <c>errorCode</c>, <c>fieldErrors</c>, <c>correlationId</c>, <c>traceId</c>.
/// </summary>
public static class ProblemFactory
{
    public static int StatusCodeFor(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.PreconditionFailed => StatusCodes.Status412PreconditionFailed,
        ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
        ErrorType.PreconditionRequired => StatusCodes.Status428PreconditionRequired,
        ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
        ErrorType.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError,
    };

    public static ProblemDetails Create(HttpContext context, Error error)
    {
        var status = StatusCodeFor(error.Type);
        var problem = new ProblemDetails
        {
            Status = status,
            // Đa ngôn ngữ (ADR-0013): câu tiếng Việt gốc tra bản dịch theo ngôn ngữ request; câu có tham số đã dịch lúc tạo (Texts.F).
            Title = Texts.T(TitleFor(status)),
            Detail = Texts.T(error.Message),
            Instance = context.Request.Path,
        };
        problem.Extensions["errorCode"] = error.Code;
        if (error.FieldErrors is { Count: > 0 })
            problem.Extensions["fieldErrors"] = error.FieldErrors.ToDictionary(f => f.Key, f => f.Value.Select(Texts.T).ToArray());
        problem.Extensions["correlationId"] = context.RequestServices.GetService<ICorrelationContext>()?.CorrelationId;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        return problem;
    }

    public static IResult ToResult(HttpContext context, Error error) => ToProblem(context, error);

    public static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult ToProblem(HttpContext context, Error error) => TypedResults.Problem(Create(context, error));

    private static string TitleFor(int status) => status switch
    {
        400 => "Dữ liệu không hợp lệ",
        401 => "Chưa xác thực",
        403 => "Không có quyền",
        404 => "Không tìm thấy",
        409 => "Xung đột trạng thái",
        412 => "Phiên bản hồ sơ đã thay đổi",
        422 => "Vi phạm quy tắc nghiệp vụ",
        428 => "Thiếu điều kiện phiên bản",
        _ => "Lỗi hệ thống",
    };
}
