using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Http;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>Đổi <see cref="Result"/> sang phản hồi HTTP để endpoint chỉ còn một dòng.</summary>
public static class ResultHttpExtensions
{
    /// <summary>200 + JSON.</summary>
    public static IResult ToOk<T>(this Result<T> result, HttpContext context) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : ProblemFactory.ToResult(context, result.Error);

    /// <summary>204.</summary>
    public static IResult ToNoContent(this Result result, HttpContext context) =>
        result.IsSuccess ? TypedResults.NoContent() : ProblemFactory.ToResult(context, result.Error);

    /// <summary>200 + JSON + header ETag lấy từ Row_Version.</summary>
    public static IResult ToOkWithETag<T>(this Result<T> result, HttpContext context) where T : IVersionedDto
    {
        if (result.IsFailure) return ProblemFactory.ToResult(context, result.Error);
        context.Response.Headers.ETag = ETag.Format(result.Value.RowVersion);
        return TypedResults.Ok(result.Value);
    }

    /// <summary>201 + Location + ETag.</summary>
    public static IResult ToCreated<T>(this Result<T> result, HttpContext context, Func<T, string> location) where T : IVersionedDto
    {
        if (result.IsFailure) return ProblemFactory.ToResult(context, result.Error);
        context.Response.Headers.ETag = ETag.Format(result.Value.RowVersion);
        return TypedResults.Created(location(result.Value), result.Value);
    }

    /// <summary>201 + Location cho bản ghi bất biến (bảng chỉ thêm – không có Row_Version/ETag).</summary>
    public static IResult ToCreatedImmutable<T>(this Result<T> result, HttpContext context, Func<T, string> location) =>
        result.IsSuccess ? TypedResults.Created(location(result.Value), result.Value) : ProblemFactory.ToResult(context, result.Error);

    /// <summary>
    /// Đọc If-Match, dựng lệnh với Row_Version mong đợi, gửi và trả 200 + ETag mới.
    /// Thiếu If-Match → 428; If-Match sai định dạng → 412 (BR-DATA-02).
    /// </summary>
    public static async Task<IResult> SendVersionedAsync<T>(
        this ISender sender, HttpContext context, Func<byte[], IRequest<Result<T>>> buildRequest, CancellationToken cancellationToken)
        where T : IVersionedDto
    {
        var version = ETag.ReadIfMatch(context.Request);
        if (version.IsFailure) return ProblemFactory.ToResult(context, version.Error);
        var result = await sender.Send(buildRequest(version.Value), cancellationToken);
        return result.ToOkWithETag(context);
    }
}

/// <summary>Chuyển đổi Row_Version (base64) ⇄ ETag.</summary>
public static class ETag
{
    public static string Format(string rowVersionBase64) => $"\"{rowVersionBase64}\"";

    public static Result<byte[]> ReadIfMatch(HttpRequest request)
    {
        var raw = request.Headers.IfMatch.ToString().Trim();
        if (string.IsNullOrEmpty(raw)) return CommonErrors.IfMatchRequired;

        if (raw.StartsWith("W/", StringComparison.Ordinal)) raw = raw[2..];
        raw = raw.Trim('"');

        var buffer = new byte[raw.Length];
        return Convert.TryFromBase64String(raw, buffer, out var written) && written > 0
            ? buffer[..written]
            : CommonErrors.VersionMismatch;
    }
}
