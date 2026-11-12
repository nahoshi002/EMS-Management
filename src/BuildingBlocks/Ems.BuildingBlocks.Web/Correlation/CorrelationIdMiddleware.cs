using System.Diagnostics;
using Ems.BuildingBlocks.Application.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Web.Correlation;

/// <summary>
/// Nhận hoặc tạo mã tương quan cho mỗi yêu cầu (NFR-OPS-002): đọc header X-Correlation-ID nếu hợp lệ,
/// trả lại trong response, đưa vào scope log và Audit_Log.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var id = context.Request.Headers[HeaderName].ToString();
        if (!IsValid(id)) id = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");

        context.Items[HeaderName] = id;
        context.Response.Headers[HeaderName] = id;

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await next(context);
        }
    }

    private static bool IsValid(string? id) =>
        !string.IsNullOrWhiteSpace(id) && id.Length <= 100 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}

public sealed class HttpCorrelationContext(IHttpContextAccessor accessor) : ICorrelationContext
{
    private string? _fallback;

    public string CorrelationId =>
        accessor.HttpContext?.Items[CorrelationIdMiddleware.HeaderName] as string
        ?? (_fallback ??= Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"));
}
