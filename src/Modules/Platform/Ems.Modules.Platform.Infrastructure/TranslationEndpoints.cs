using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.BuildingBlocks.Web.Security;
using Ems.Modules.Platform.Application.Translations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Ems.Modules.Platform.Infrastructure;

public sealed record SaveTranslationRequest(string Language, string Key, string? Value);

/// <summary>Thư viện ngôn ngữ (ADR-0013, 2026-12-06) – quyền SYS.Language.Manage.</summary>
internal static class TranslationEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var g = api.MapResource("Translation", "SYS");

        g.MapGet("/", async ([FromQuery(Name = "Language")] string language, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetTranslationLibraryQuery(language), ct)).ToOk(http))
            .RequirePermissionOf<GetTranslationLibraryQuery>()
            .Produces<TranslationLibraryDto>()
            .WithSummary("Thư viện ngôn ngữ: bản gốc chữ máy chủ + mọi bản sửa (server/web/app) của một ngôn ngữ");

        g.MapPut("/", async (SaveTranslationRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                // If-Match bắt buộc khi khóa đã có dòng bản sửa (máy chủ báo 428 nếu thiếu); khóa mới thì không cần.
                byte[]? version = null;
                if (!string.IsNullOrWhiteSpace(http.Request.Headers.IfMatch.ToString()))
                {
                    var read = ETag.ReadIfMatch(http.Request);
                    if (read.IsFailure) return ProblemFactory.ToResult(http, read.Error);
                    version = read.Value;
                }
                var result = await sender.Send(new SaveTranslationCommand(body.Language, body.Key, body.Value, version), ct);
                return result.IsFailure ? ProblemFactory.ToResult(http, result.Error) : Results.Ok(result.Value);
            })
            .RequirePermissionOf<SaveTranslationCommand>()
            .Produces<TranslationOverrideDto>()
            .WithSummary("Lưu một bản sửa (giá trị trống = bỏ bản sửa, dùng lại bản gốc); áp dụng ngay");
    }
}
