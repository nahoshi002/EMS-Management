using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Security;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.Modules.Documents.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Documents.Infrastructure;

/// <summary>DOC · Tài liệu và văn bản (schema Document). GĐ 1: Document, Document_Version, Document_Link, Document_Read.</summary>
public sealed class DocumentsModule : IModule
{
    public string Code => "DOC";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<DocumentsDbContext>(configuration, DocumentsDbContext.SchemaName);
        services.AddDataCorrection<DocumentsDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<IDocumentsDbContext>(sp => sp.GetRequiredService<DocumentsDbContext>());
        services.AddDocumentsApplication();
        services.AddOptions<DocumentOptions>().Bind(configuration.GetSection(DocumentOptions.SectionName));
        services.AddOptions<DocumentRetentionOptions>().Bind(configuration.GetSection("Documents:Retention"));
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Jobs.IScheduledJob, DocumentRetentionJob>();
        // B4, LN-C15: thông báo giao xử lý / yêu cầu đọc / phát hành tạo từ sự kiện Outbox (ghi cùng giao dịch nghiệp vụ).
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, DocumentAssignedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, DocumentReadRequestedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, DocumentPublishedHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var maxUpload = api.ServiceProvider.GetRequiredService<IOptions<DocumentOptions>>().Value.MaxFileSizeBytes;
        var documents = api.MapResource("Document", "DOC");

        documents.MapGet("/", async ([AsParameters] DocumentListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDocumentsQuery(p.ToPageRequest(), p.Search, p.Status, p.Type, p.Classification), ct)).ToOk(http))
            .WithSummary("API-DOC-01 · Danh sách, tìm kiếm văn bản trong phạm vi quyền (FR-DOC-007)");

        documents.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetDocumentQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-DOC-03 · Chi tiết văn bản");

        documents.MapPost("/", async (SaveDocumentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateDocumentCommand(body.Code, body.Name, body.Type, body.Classification), ct))
                .ToCreated(http, d => $"{ModuleExtensions.ApiPrefix}/Document/{d.Id}"))
            .WithSummary("API-DOC-02 · Tạo bản nháp");

        documents.MapPatch("/{id:guid}", (Guid id, SaveDocumentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateDocumentCommand(id, v, body.Code, body.Name, body.Type, body.Classification), ct))
            .WithSummary("API-DOC-04 · Cập nhật bản nháp (If-Match)");

        documents.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                return (await sender.Send(new SubmitDocumentCommand(id), ct)).ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
            })
            .WithSummary("API-DOC-05 · Trình duyệt qua SYS Workflow (202); duyệt xong văn bản chuyển Reviewed");

        documents.MapPost("/{id:guid}/Sign", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SignDocumentCommand(id, v), ct))
            .WithSummary("AC08 · Ghi nhận đã ký (If-Match)");

        // Ký số VNPT SmartCA (2026-11-28): không đổi trạng thái quy trình; bản đã ký thành phiên bản mới.
        documents.MapPost("/{id:guid}/Digital_Signing", async (Guid id, Ems.Modules.Platform.Contracts.SigningStartBody body, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new StartDocumentSigningCommand(id, body.SignerIdNumber ?? ""), ct)).ToOk(http))
            .RequirePermissionOf<StartDocumentSigningCommand>()
            .Produces<Ems.Modules.Platform.Contracts.SigningRequestInfo>()
            .WithSummary("Ký số VNPT SmartCA phiên bản PDF mới nhất của văn bản đã duyệt – người ký xác nhận trên app; bản đã ký thành phiên bản mới");
        documents.MapGet("/{id:guid}/Digital_Signing", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetDocumentSigningQuery(id), ct)).ToOk(http))
            .Produces<IReadOnlyList<Ems.Modules.Platform.Contracts.SigningRequestInfo>>()
            .WithSummary("Trạng thái ký số của văn bản (lượt ký mới nhất)");

        documents.MapPost("/{id:guid}/Publish", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new PublishDocumentCommand(id, v), ct))
            .WithSummary("SQ11 · Phát hành bản bất biến (If-Match)");

        documents.MapPost("/{id:guid}/Publish_Direct", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new PublishDirectDocumentCommand(id, v), ct))
            .WithSummary("Phát hành một bước từ Nháp khi tắt trình duyệt văn bản (ADR-0010, If-Match)");

        documents.MapPost("/{id:guid}/Supersede", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SupersedeDocumentCommand(id, v), ct))
            .WithSummary("AC08 · Đánh dấu đã bị thay thế (If-Match)");

        documents.MapPost("/{id:guid}/Archive", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ArchiveDocumentCommand(id, v), ct))
            .WithSummary("AC08 · Lưu trữ (If-Match)");

        documents.MapGet("/{id:guid}/Versions", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDocumentVersionsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-DOC-004 · Các phiên bản tệp");

        documents.MapGet("/{id:guid}/Versions/Current", async (Guid id, [FromQuery(Name = "Effective_On")] DateOnly? on,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetCurrentDocumentVersionQuery(id, on), ct)).ToOk(http))
            .WithSummary("FR-DOC-004 · Bản hiện hành tại một ngày");

        documents.MapPost("/{id:guid}/Versions", async (Guid id, IFormFile file,
                    [FromForm(Name = "effectiveFrom")] DateOnly? effectiveFrom, [FromForm(Name = "effectiveTo")] DateOnly? effectiveTo,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new UploadDocumentVersionCommand(id, file.FileName, content, effectiveFrom, effectiveTo), ct))
                        .ToCreatedImmutable(http, v => $"{ModuleExtensions.ApiPrefix}/Document/{id}/Versions");
                })
            .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
            .WithMetadata(new RequestSizeLimitAttribute(maxUpload + 1024 * 1024))
            .RequirePermissionOf<UploadDocumentVersionCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("FR-DOC-005 · Tải lên phiên bản tệp (multipart: file, effectiveFrom, effectiveTo) – chỉ khi còn nháp");

        documents.MapGet("/{id:guid}/Links", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDocumentLinksQuery(id), ct)).ToOk(http))
            .WithSummary("FR-DOC-005 · Hồ sơ nghiệp vụ liên kết");

        documents.MapPost("/{id:guid}/Links", async (Guid id, CreateDocumentLinkRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateDocumentLinkCommand(id, body.SourceType, body.SourceId, body.AccessPolicy), ct))
                .ToCreated(http, l => $"{ModuleExtensions.ApiPrefix}/Document/{id}/Links"))
            .WithSummary("FR-DOC-005 · Liên kết hồ sơ nguồn (vd Employee) – chỉ khi còn nháp");

        var versions = api.MapResource("Document_Version", "DOC");

        versions.MapGet("/{id:guid}/Download", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new DownloadDocumentVersionQuery(id), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);

                var file = result.Value;
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers["X-Content-SHA256"] = file.Checksum;
                return Results.File(file.Content, file.MimeType, file.FileName);
            })
            .WithSummary("API-DOC-07 · Tải tệp sau kiểm tra quyền tài liệu và hồ sơ nguồn (FR-DOC-006, SQ11)");

        versions.MapPost("/{id:guid}/Read", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ConfirmDocumentReadCommand(id), ct)).ToOk(http))
            .WithSummary("FR-DOC-008 · Xác nhận đã đọc phiên bản này");

        versions.MapGet("/{id:guid}/Reads", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDocumentReadsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-DOC-008 · Ai đã xác nhận đọc phiên bản này");

        RegistryEndpoints.Map(api, maxUpload);
    }
}

internal sealed class DocumentListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public DocumentStatus? Status { get; set; }

    [FromQuery(Name = "Type")]
    public string? Type { get; set; }

    [FromQuery(Name = "Classification")]
    public string? Classification { get; set; }
}
