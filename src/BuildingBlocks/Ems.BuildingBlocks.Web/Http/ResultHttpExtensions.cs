using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>
/// Đổi <see cref="Result"/> sang phản hồi HTTP để endpoint chỉ còn một dòng. Kiểu trả về cụ thể (<c>Results&lt;Ok&lt;T&gt;, ProblemHttpResult&gt;</c>…)
/// để OpenAPI ghi schema phản hồi – web sinh kiểu TypeScript từ đó (frontend-react.instructions.md).
/// </summary>
public static class ResultHttpExtensions
{
    /// <summary>200 + JSON.</summary>
    public static Results<Ok<T>, ProblemHttpResult> ToOk<T>(this Result<T> result, HttpContext context) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : ProblemFactory.ToProblem(context, result.Error);

    /// <summary>204.</summary>
    public static Results<NoContent, ProblemHttpResult> ToNoContent(this Result result, HttpContext context) =>
        result.IsSuccess ? TypedResults.NoContent() : ProblemFactory.ToProblem(context, result.Error);

    /// <summary>200 + JSON + header ETag lấy từ Row_Version.</summary>
    public static Results<Ok<T>, ProblemHttpResult> ToOkWithETag<T>(this Result<T> result, HttpContext context) where T : IVersionedDto
    {
        if (result.IsFailure) return ProblemFactory.ToProblem(context, result.Error);
        context.Response.Headers.ETag = ETag.Format(result.Value.RowVersion);
        return TypedResults.Ok(result.Value);
    }

    /// <summary>201 + Location + ETag.</summary>
    public static Results<Created<T>, ProblemHttpResult> ToCreated<T>(this Result<T> result, HttpContext context, Func<T, string> location)
        where T : IVersionedDto
    {
        if (result.IsFailure) return ProblemFactory.ToProblem(context, result.Error);
        context.Response.Headers.ETag = ETag.Format(result.Value.RowVersion);
        return TypedResults.Created(location(result.Value), result.Value);
    }

    /// <summary>202 + Location (việc nền/quy trình duyệt – SQ00).</summary>
    public static Results<Accepted<T>, ProblemHttpResult> ToAccepted<T>(this Result<T> result, HttpContext context, Func<T, string?> location) =>
        result.IsSuccess ? TypedResults.Accepted(location(result.Value), result.Value) : ProblemFactory.ToProblem(context, result.Error);
    /// <summary>201 + Location cho bản ghi bất biến (bảng chỉ thêm – không có Row_Version/ETag).</summary>
    public static Results<Created<T>, ProblemHttpResult> ToCreatedImmutable<T>(this Result<T> result, HttpContext context, Func<T, string> location) =>
        result.IsSuccess ? TypedResults.Created(location(result.Value), result.Value) : ProblemFactory.ToProblem(context, result.Error);

    /// <summary>
    /// Đọc If-Match, dựng lệnh với Row_Version mong đợi, gửi và trả 200 + ETag mới.
    /// Thiếu If-Match → 428; If-Match sai định dạng → 412 (BR-DATA-02).
    /// </summary>
    public static async Task<Results<Ok<T>, ProblemHttpResult>> SendVersionedAsync<T>(
        this ISender sender, HttpContext context, Func<byte[], IRequest<Result<T>>> buildRequest, CancellationToken cancellationToken)
        where T : IVersionedDto
    {
        var version = ETag.ReadIfMatch(context.Request);
        if (version.IsFailure) return ProblemFactory.ToProblem(context, version.Error);
        var result = await sender.Send(buildRequest(version.Value), cancellationToken);
        return result.ToOkWithETag(context);
    }

    /// <summary>
    /// Như <see cref="SendVersionedAsync{T}"/> cho lệnh trình duyệt trả 202 (quy tắc 9 – rà soát 2026-12-11 B6): thiếu If-Match → 428, Row_Version đã đổi → 412.
    /// </summary>
    public static async Task<Results<Accepted<T>, ProblemHttpResult>> SendVersionedAcceptedAsync<T>(
        this ISender sender, HttpContext context, Func<byte[], IRequest<Result<T>>> buildRequest, Func<T, string?> location,
        CancellationToken cancellationToken)
    {
        var version = ETag.ReadIfMatch(context.Request);
        if (version.IsFailure) return ProblemFactory.ToProblem(context, version.Error);
        return (await sender.Send(buildRequest(version.Value), cancellationToken)).ToAccepted(context, location);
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
