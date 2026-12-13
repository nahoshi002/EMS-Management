using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using System.Text.Json;
using Ems.BuildingBlocks.Web.Security;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Imports;
using Ems.Modules.Platform.Application.Integration;
using Ems.Modules.Platform.Application.Instances;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Platform.Infrastructure;

/// <summary>SYS · Nền tảng: quy trình duyệt dùng chung (schema Platform). GĐ 1: Workflow_Definition/Version/Instance/Task.</summary>
public sealed class PlatformModule : IModule
{
    public string Code => "SYS";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<PlatformDbContext>(configuration, PlatformDbContext.SchemaName, PlatformDbContext.HistoryTable);
        services.AddDataCorrection<PlatformDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<IPlatformDbContext>(sp => sp.GetRequiredService<PlatformDbContext>());
        services.AddPlatformApplication();
        services.AddScoped<IOutboxMessageHandler, WorkflowCompletedOutboxHandler>();
        services.AddOptions<ImportOptions>().Bind(configuration.GetSection(ImportOptions.SectionName));
        services.AddOptions<Application.Exports.ExportOptions>().Bind(configuration.GetSection(Application.Exports.ExportOptions.SectionName));
        // Ký số VNPT SmartCA (2026-11-28): API SP769; Worker chạy Signing.SigningProcessor.
        services.AddOptions<Application.Signing.SmartCaOptions>().Bind(configuration.GetSection(Application.Signing.SmartCaOptions.SectionName));
        services.AddHttpClient("smartca", c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<Signing.ISmartCaClient, Signing.HttpSmartCaClient>();
        services.AddSingleton<Signing.FakeSmartCaClient>();
        services.AddScoped<Signing.SigningExecutor>();
        services.AddScoped<Application.Override.IOverrideLogReader, OverrideLogReader>();
        // Trợ lý AI (2026-12-10, ADR-0017): Claude Messages API + công cụ chỉ đọc; hạn mức đếm từ Audit_Log; chỉ mục hướng dẫn nạp một lần.
        services.AddSingleton<Application.Assistant.IAssistantModel, Assistant.ClaudeAssistantModel>();
        services.AddScoped<Application.Assistant.IAssistantUsageCounter, Assistant.AuditAssistantUsageCounter>();
        services.AddSingleton<Application.Assistant.IUserGuideIndex, Assistant.FileUserGuideIndex>();
    }

    /// <summary>
    /// Thư viện ngôn ngữ (ADR-0013): bản sửa chữ giao diện của web/app theo ngôn ngữ – không cần đăng nhập (trang đăng nhập, khảo sát công khai
    /// cũng dùng); chỉ có chữ giao diện, không có dữ liệu nghiệp vụ. Khóa trả về đã bỏ tiền tố "web:"/"app:".
    /// </summary>
    public void MapPublicEndpoints(IEndpointRouteBuilder app) =>
        app.MapGet($"{ModuleExtensions.ApiPrefix}/Public/Translation/{{scope}}/{{language}}",
                (string scope, string language, BuildingBlocks.Infrastructure.Localization.EmsTextProvider texts, HttpContext http) =>
                {
                    if (scope is not ("web" or "app") || Languages.Match(language) is not { } code) return Results.NotFound();
                    http.Response.Headers.CacheControl = "no-cache";
                    return Results.Ok(texts.Overrides(code, scope + ":"));
                })
            .AllowAnonymous().WithTags("SYS")
            .Produces<IReadOnlyDictionary<string, string>>()
            .WithSummary("Thư viện ngôn ngữ: bản sửa chữ giao diện web/app theo ngôn ngữ (vi | en)");

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        MapDefinitions(api);
        MapInstances(api);
        MapTasks(api);
        MapImports(api);
        MapIntegration(api);
        MapExports(api);
        MapSettings(api);
        MapSigning(api);
        OverrideEndpoints.MapOverride(api);
        WorkflowPolicyEndpoints.Map(api);
        TranslationEndpoints.Map(api);
        Assistant.AssistantEndpoints.Map(api);
    }

    /// <summary>Module cấu hình (quyết định 2026-11-23): tham số tích hợp sửa trên màn hình, áp dụng ngay.</summary>
    private static void MapSettings(IEndpointRouteBuilder api)
    {
        var settings = api.MapResource("System_Setting", "SYS");
        settings.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Settings.GetSystemSettingsQuery(), ct)).ToOk(http))
            .Produces<Application.Settings.SystemSettingsDto>()
            .WithSummary("Cấu hình hệ thống: tham số theo nhóm, giá trị đang áp dụng (không trả khóa bí mật), nguồn giá trị");
        settings.MapPut("/", async (SaveSystemSettingsRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Settings.SaveSystemSettingsCommand(body.Changes ?? []), ct)).ToOk(http))
            .RequirePermissionOf<Application.Settings.SaveSystemSettingsCommand>()
            .Produces<Application.Settings.SystemSettingsDto>()
            .WithSummary("Lưu tham số (áp dụng ngay, ưu tiên hơn biến môi trường); Reset = dùng lại biến môi trường/mặc định; bí mật để trống = giữ nguyên");
    }

    /// <summary>Ký số VNPT SmartCA (2026-11-28): báo cáo PDF tải về; lượt ký và tệp đã ký chỉ người yêu cầu xem/tải.</summary>
    private static void MapSigning(IEndpointRouteBuilder api)
    {
        var signing = api.MapResource("Signing_Request", "SYS");
        signing.MapPost("/", async (IFormFile file, [FromForm(Name = "signerIdNumber")] string? signerIdNumber,
                    [FromForm(Name = "description")] string? description, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new Application.Signing.StartFileSigningCommand(file.FileName, content, signerIdNumber ?? "", description), ct))
                        .ToOk(http);
                })
            .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
            .WithMetadata(new RequestSizeLimitAttribute(21 * 1024 * 1024))
            .Produces<SigningRequestInfo>()
            .WithSummary("Ký số VNPT SmartCA một báo cáo PDF (multipart: file, signerIdNumber, description) – người ký xác nhận trên app");
        signing.MapGet("/Availability", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Signing.GetSigningAvailabilityQuery(), ct)).ToOk(http))
            .Produces<Application.Signing.SigningAvailabilityDto>()
            .WithSummary("Ký số VNPT SmartCA đã cấu hình chưa (giả lập hay thật)");
        signing.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Signing.ListMySigningRequestsQuery(), ct)).ToOk(http))
            .Produces<IReadOnlyList<SigningRequestInfo>>()
            .WithSummary("Các lượt ký số của tôi (mới nhất trước)");
        signing.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Signing.GetMySigningRequestQuery(id), ct)).ToOk(http))
            .Produces<SigningRequestInfo>()
            .WithSummary("Trạng thái một lượt ký số của tôi");
        signing.MapGet("/{id:guid}/File", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new Application.Signing.DownloadSignedFileQuery(id), ct);
                return result.IsSuccess ? Results.File(result.Value.Content, "application/pdf", result.Value.FileName) : ProblemFactory.ToResult(http, result.Error);
            })
            .WithSummary("Tải bản PDF đã ký số của lượt ký do tôi yêu cầu");
    }

    private static void MapExports(IEndpointRouteBuilder api)
    {
        var exports = api.MapResource("Export", "SYS");

        exports.MapGet("/Types", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Exports.ListExportTypesQuery(), ct)).ToOk(http))
            .WithSummary("FR-SYS-006 · Loại dữ liệu tôi được xuất và tham số lọc");

        exports.MapGet("/", async ([FromQuery(Name = "Type")] string type, [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http,
                CancellationToken ct) =>
            {
                if (!Ems.BuildingBlocks.Application.Exports.ExportFormats.TryParse(format, Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv, out var parsed)
                    || parsed == Ems.BuildingBlocks.Application.Exports.ExportFormat.Pdf)
                    return ProblemFactory.ToProblem(http, Ems.SharedKernel.Results.Error.Validation("Format", "Format phải là csv hoặc xlsx."));
                // Mọi tham số khác Type/Format là bộ lọc của loại dữ liệu (giống API danh sách tương ứng).
                // Filter (lặp được) = lọc theo cột như màn danh sách (ADR-0011), tách riêng vì một khóa có nhiều giá trị.
                var filters = http.Request.Query.Where(q => !q.Key.Equals("Type", StringComparison.OrdinalIgnoreCase) && !q.Key.Equals("Format", StringComparison.OrdinalIgnoreCase)
                        && !q.Key.Equals("Filter", StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(q => q.Key, q => (string?)q.Value.ToString(), StringComparer.OrdinalIgnoreCase);
                var columnFilters = http.Request.Query.Where(q => q.Key.Equals("Filter", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(q => q.Value).OfType<string>().ToList();
                var result = await sender.Send(new Application.Exports.ExportDataQuery(type, filters, parsed, columnFilters), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers["X-Export-Rows"] = result.Value.Rows.ToString();
                return Results.File(result.Value.Content, Ems.BuildingBlocks.Application.Exports.ExportFormats.ContentType(parsed), result.Value.FileName);
            })
            .WithSummary("FR-SYS-006 · Xuất danh sách theo quyền (Format=csv|xlsx): Type = loại trong /Export/Types + bộ lọc như API danh sách");
    }

    private static void MapImports(IEndpointRouteBuilder api)
    {
        var maxUpload = api.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ImportOptions>>().Value.MaxFileSizeBytes;
        var imports = api.MapResource("Import_Batch", "SYS");

        imports.MapGet("/Types", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListImportTypesQuery(), ct)).ToOk(http))
            .WithSummary("FR-SYS-006 · Loại nhập đang hỗ trợ và cột của mẫu");

        imports.MapGet("/Template", async ([FromQuery(Name = "Type")] string type, [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http,
                CancellationToken ct) =>
            {
                if (!Ems.BuildingBlocks.Application.Exports.ExportFormats.TryParse(format, Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv, out var parsed)
                    || parsed == Ems.BuildingBlocks.Application.Exports.ExportFormat.Pdf)
                    return ProblemFactory.ToProblem(http, Ems.SharedKernel.Results.Error.Validation("Format", "Format phải là csv hoặc xlsx."));
                var result = await sender.Send(new GetImportTemplateQuery(type, parsed), ct);
                return result.IsSuccess
                    ? Results.File(result.Value, Ems.BuildingBlocks.Application.Exports.ExportFormats.ContentType(parsed),
                        $"mau-nhap-{type}.{Ems.BuildingBlocks.Application.Exports.ExportFormats.Extension(parsed)}")
                    : ProblemFactory.ToResult(http, result.Error);
            })
            .WithSummary("FR-SYS-006 · Tải mẫu nhập: Format=csv (UTF-8, mặc định) hoặc xlsx (có ghi chú cột và trang Hướng dẫn)");

        imports.MapGet("/", async ([AsParameters] ImportBatchListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListImportBatchesQuery(p.ToPageRequest(), p.Type, p.Status, p.Search), ct)).ToOk(http))
            .WithSummary("Danh sách lô nhập");

        imports.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetImportBatchQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("Chi tiết lô nhập");

        imports.MapPost("/", async ([FromForm(Name = "type")] string type, IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new ValidateImportCommand(type, content), ct))
                        .ToCreated(http, r => $"{ModuleExtensions.ApiPrefix}/Import_Batch/{r.Batch.Id}");
                })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(maxUpload + 1024 * 1024))
            .RequirePermissionOf<ValidateImportCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("FR-SYS-006 · Bước 1: tải tệp và kiểm tra trước ghi (multipart: type, file) – chưa ghi dữ liệu");

        imports.MapPost("/{id:guid}/Commit", async (Guid id, IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    var version = ETag.ReadIfMatch(http.Request);
                    if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new CommitImportCommand(id, version.Value, content), ct)).ToOkWithETag(http);
                })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(maxUpload + 1024 * 1024))
            .RequirePermissionOf<CommitImportCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("FR-SYS-006 · Bước 2: xác nhận, gửi lại đúng tệp đã kiểm tra, ghi dòng hợp lệ (If-Match)");

        imports.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelImportCommand(id, v), ct))
            .WithSummary("Hủy lô chưa ghi (If-Match)");

        imports.MapGet("/{id:guid}/Errors", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new DownloadImportErrorsQuery(id), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                http.Response.Headers.CacheControl = "no-store";
                var xlsx = result.Value.IsXlsx;
                return Results.File(result.Value.Content,
                    xlsx ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" : "text/csv; charset=utf-8", $"loi-nhap-{id}.{(xlsx ? "xlsx" : "csv")}");
            })
            .WithSummary("FR-SYS-006 · Tệp lỗi từng dòng (cùng định dạng tệp đã nhập: CSV hoặc xlsx)");
    }

    private static void MapIntegration(IEndpointRouteBuilder api)
    {
        var messages = api.MapResource("Integration_Message", "SYS");

        messages.MapPost("/Inbound", async (ReceiveIntegrationMessageRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ReceiveIntegrationMessageCommand(body.SystemCode, body.ExternalEventId, body.MessageType, body.Payload), ct))
                .ToOk(http))
            .WithSummary("BR-INT-01 · Nhận sự kiện từ hệ thống ngoài (tài khoản dịch vụ); gửi lại cùng mã không tạo giao dịch thứ hai");

        messages.MapGet("/", async ([AsParameters] IntegrationMessageListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListIntegrationMessagesQuery(p.ToPageRequest(), p.Status, p.SystemCode, p.Direction, p.ExternalEventId, p.Search, p.NeedsAttention == true), ct))
                .ToOk(http))
            .WithSummary("NFR-INT-001 · Sổ tích hợp và danh sách cần đối soát (Status=Needs_Reconciliation)");

        messages.MapPost("/{id:guid}/Reconcile", (Guid id, ReconcileIntegrationMessageRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ReconcileIntegrationMessageCommand(id, v, body.AllowRetry, body.Reason), ct))
            .WithSummary("BR-INT-01 · Đối soát có lý do: cho nạp lại hoặc đóng (If-Match)");
    }

    private static void MapDefinitions(IEndpointRouteBuilder api)
    {
        var definitions = api.MapResource("Workflow_Definition", "SYS");

        definitions.MapGet("/", async ([FromQuery(Name = "Resource_Type")] string? resourceType, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new ListWorkflowDefinitionsQuery(resourceType), ct)).ToOk(http))
            .WithSummary("FR-SYS-002 · Danh sách quy trình");

        definitions.MapGet("/Coverage", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListWorkflowCoverageQuery(), ct)).ToOk(http))
            .WithSummary("FR-SYS-002 · Loại hồ sơ nào chưa có quy trình đang hiệu lực");

        definitions.MapPost("/", async (CreateWorkflowDefinitionRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateWorkflowDefinitionCommand(body.Code, body.Name, body.ResourceType), ct))
                .ToCreated(http, d => $"{ModuleExtensions.ApiPrefix}/Workflow_Definition/{d.Id}"))
            .WithSummary("FR-SYS-002 · Tạo quy trình cho một loại hồ sơ");

        definitions.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeWorkflowDefinitionStatusCommand(id, v, WorkflowDefinitionStatus.Inactive), ct))
            .WithSummary("FR-SYS-001 · Ngừng dùng quy trình (If-Match) – không xóa");

        definitions.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeWorkflowDefinitionStatusCommand(id, v, WorkflowDefinitionStatus.Active), ct))
            .WithSummary("Dùng lại quy trình (If-Match)");

        definitions.MapGet("/{id:guid}/Versions", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListWorkflowVersionsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-SYS-002 · Các phiên bản quy trình");

        definitions.MapPost("/{id:guid}/Versions", async (Guid id, SaveWorkflowVersionRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new CreateWorkflowVersionCommand(id, Raw(body.Definition), body.EffectiveFrom), ct))
                .ToCreated(http, v => $"{ModuleExtensions.ApiPrefix}/Workflow_Version/{v.Id}"))
            .WithSummary("FR-SYS-002 · Tạo phiên bản nháp (definition: steps/order/approver/minAmount – NV-02)");

        var versions = api.MapResource("Workflow_Version", "SYS");

        versions.MapPatch("/{id:guid}", (Guid id, SaveWorkflowVersionRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateWorkflowVersionCommand(id, v, Raw(body.Definition), body.EffectiveFrom), ct))
            .WithSummary("Sửa phiên bản nháp (If-Match)");

        versions.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ActivateWorkflowVersionCommand(id, v), ct))
            .WithSummary("FR-SYS-002 · Kích hoạt phiên bản – áp dụng cho hồ sơ trình từ ngày hiệu lực (If-Match)");

        versions.MapPost("/{id:guid}/Retire", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new RetireWorkflowVersionCommand(id, v), ct))
            .WithSummary("Ngừng áp dụng cho hồ sơ mới; hồ sơ đang chạy giữ phiên bản (If-Match)");
    }

    private static void MapInstances(IEndpointRouteBuilder api)
    {
        var instances = api.MapResource("Workflow_Instance", "SYS");

        instances.MapGet("/", async ([AsParameters] WorkflowInstanceListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListWorkflowInstancesQuery(p.ToPageRequest(), p.Status, p.ResourceType, p.ResourceId,
                    p.CreatedFrom, p.CreatedTo, p.Search), ct)).ToOk(http))
            .WithSummary("API-SYS-01 · Danh sách quy trình trong phạm vi quyền (Created_From/Created_To để xem chi tiết từ báo cáo)");

        instances.MapGet("/Progress", async ([FromQuery(Name = "Resource_Type")] string resourceType, [FromQuery(Name = "Resource_ID")] Guid resourceId,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetWorkflowProgressQuery(resourceType, resourceId), ct)).ToOk(http))
            .Produces<WorkflowProgressResult>()
            .WithSummary("Tiến trình duyệt của một hồ sơ: bước, người đang chờ (ai xem được hồ sơ thì xem được)");

        instances.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to,
                    [FromQuery(Name = "Resource_Type")] string? resourceType, [FromQuery(Name = "Format")] string? format,
                    [FromQuery(Name = "Section")] string? section, ISender sender, Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi humanResource,
                    HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                var export = file is not null; // csv/xlsx/pdf cùng ghi nhật ký xuất như CSV trước đây
                var result = await sender.Send(new GetWorkflowReportQuery(from, to, resourceType, export), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                if (file is not { } f) return Results.Ok(result.Value);
                if (f == Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv)
                    return Results.File(WorkflowReportCsv.Write(result.Value, section), "text/csv; charset=utf-8",
                        $"bao-cao-quy-trinh-{section ?? "tong-hop"}-{result.Value.From:yyyyMMdd}.csv");
                var document = await WorkflowReportDocument.BuildAsync(result.Value, resourceType, humanResource, ct);
                return ReportFiles.File(http, f, () => WorkflowReportCsv.Write(result.Value, section), () => document,
                    $"bao-cao-quy-trinh-{result.Value.From:yyyyMMdd}");
            })
            .Produces<WorkflowReportDto>()
            .WithSummary("API-SYS-06 · Báo cáo quy trình: loại × trạng thái, thời gian xử lý, theo đơn vị người trình, hàng chờ (Format=json|csv|xlsx|pdf; csv: Section=Summary|Units|Queue)");

        instances.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetWorkflowInstanceQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-SYS-03 · Chi tiết quy trình và các bước");

        instances.MapPost("/", async (CreateWorkflowInstanceRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateWorkflowInstanceCommand(body.ResourceType, body.ResourceId), ct))
                .ToCreated(http, i => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{i.Id}"))
            .WithSummary("API-SYS-02 · Tạo quy trình nháp cho hồ sơ");

        instances.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(await sender.Send(new SubmitWorkflowInstanceCommand(id), ct), http))
            .WithSummary("API-SYS-05 · Trình duyệt (202; Submitted = đang chờ xác định người duyệt)");

        instances.MapPost("/{id:guid}/Withdraw", (Guid id, WorkflowReasonRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new WithdrawWorkflowInstanceCommand(id, v, body.Reason), ct))
            .WithSummary("FR-SYS-003 · Người trình rút hồ sơ, có lý do (If-Match)");

        instances.MapPost("/{id:guid}/Cancel", (Guid id, WorkflowReasonRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelWorkflowInstanceCommand(id, v, body.Reason), ct))
            .WithSummary("FR-SYS-003 · Hủy quy trình, có lý do (If-Match)");

        instances.MapPost("/{id:guid}/Resolve-Approvers", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ResolveWorkflowApproversCommand(id), ct)).ToOkWithETag(http))
            .WithSummary("FR-SYS-004 · Xác định lại người duyệt cho quy trình đang giữ chờ");
    }

    private static void MapTasks(IEndpointRouteBuilder api)
    {
        var tasks = api.MapResource("Workflow_Task", "SYS");

        tasks.MapGet("/", async ([FromQuery(Name = "Status")] WorkflowTaskStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMyWorkflowTasksQuery(status), ct)).ToOk(http))
            .WithSummary("Hàng đợi duyệt của tôi (kể cả việc được ủy quyền)");

        tasks.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetWorkflowTaskDetailQuery(id), ct)).ToOk(http))
            .Produces<WorkflowTaskDetailDto>()
            .WithSummary("Chi tiết một việc duyệt: tóm tắt hồ sơ (che trường nhạy cảm theo quyền người xem) và lịch sử các bước – người được giao/được ủy quyền");

        tasks.MapPost("/{id:guid}/Decide", async (Guid id, DecideWorkflowTaskRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!Enum.TryParse<WorkflowTaskDecision>(body.Decision, ignoreCase: false, out var decision))
                    return ProblemFactory.ToProblem(http, Ems.SharedKernel.Results.Error.Validation("decision",
                        "decision phải là Approved, Rejected hoặc Returned."));
                return (await sender.Send(new DecideWorkflowTaskCommand(id, decision, body.Reason), ct)).ToOk(http);
            })
            .WithSummary("API-SYS-07 · Duyệt, từ chối hoặc trả bổ sung một bước (200/409)");
    }

    private static string Raw(JsonElement definition) => JsonBody.RawText(definition);

    private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(Ems.SharedKernel.Results.Result<WorkflowInstanceDto> result, HttpContext http) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
}

internal sealed class ImportBatchListParameters : PageQueryParameters
{
    [FromQuery(Name = "Type")]
    public string? Type { get; set; }

    [FromQuery(Name = "Status")]
    public ImportBatchStatus? Status { get; set; }
}

internal sealed class IntegrationMessageListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public IntegrationMessageStatus? Status { get; set; }

    [FromQuery(Name = "System_Code")]
    public string? SystemCode { get; set; }

    /// <summary>Cần đối soát hoặc được thử lại – thẻ trang chủ SYS.Integration_Attention.</summary>
    [FromQuery(Name = "Needs_Attention")]
    public bool? NeedsAttention { get; set; }

    [FromQuery(Name = "Direction")]
    public IntegrationMessageDirection? Direction { get; set; }

    [FromQuery(Name = "External_Event_ID")]
    public string? ExternalEventId { get; set; }
}

internal sealed class WorkflowInstanceListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public WorkflowInstanceStatus? Status { get; set; }

    [FromQuery(Name = "Resource_Type")]
    public string? ResourceType { get; set; }

    [FromQuery(Name = "Resource_ID")]
    public Guid? ResourceId { get; set; }

    [FromQuery(Name = "Created_From")]
    public DateOnly? CreatedFrom { get; set; }

    [FromQuery(Name = "Created_To")]
    public DateOnly? CreatedTo { get; set; }
}

/// <summary>Worker: chuyển <see cref="WorkflowInstanceCompleted"/> cho phân hệ sở hữu hồ sơ (SQ00, CL09 L01).</summary>
internal sealed class WorkflowCompletedOutboxHandler(WorkflowOutcomeDispatcher dispatcher, ILogger<WorkflowCompletedOutboxHandler> logger)
    : IOutboxMessageHandler
{
    public string EventType => nameof(WorkflowInstanceCompleted);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var completed = message.ReadData<WorkflowInstanceCompleted>();
        if (completed is null)
        {
            logger.LogError("Không đọc được WorkflowInstanceCompleted trong Outbox {OutboxId}.", message.Id);
            return OutboxHandleResult.Failed;
        }

        await dispatcher.DispatchAsync(message.SourceId, completed, cancellationToken);
        return OutboxHandleResult.Done;
    }
}
public sealed record SaveSystemSettingsRequest(IReadOnlyList<Ems.Modules.Platform.Application.Settings.SettingChange>? Changes);
