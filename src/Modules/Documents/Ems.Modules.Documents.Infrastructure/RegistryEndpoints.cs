using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Web.Security;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Documents.Infrastructure;

/// <summary>Hoàn thiện DOC (chốt 2026-11-14): danh mục loại, sổ văn bản, tạo kèm tệp, giao xử lý, yêu cầu xác nhận đã đọc.</summary>
internal static class RegistryEndpoints
{
    public static void Map(IEndpointRouteBuilder api, long maxUpload)
    {
        var types = api.MapResource("Document_Type", "DOC");
        types.MapGet("/", async ([FromQuery(Name = "Include_Inactive")] bool? includeInactive, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDocumentTypesQuery(includeInactive ?? false), ct)).ToOk(http))
            .WithSummary("Danh mục loại văn bản (mặc định chỉ loại đang dùng)");
        types.MapPost("/", async (SaveDocumentTypeRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SaveDocumentTypeCommand(null, null, b.Code, b.Name, b.Symbol, b.RetentionYears, b.NumberMode, b.NumberPattern, b.ApprovalMode, b.IssuerMode, b.IssuerDepartmentId), ct))
                .ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Document_Type/{x.Id}"))
            .WithSummary("Thêm loại văn bản");
        types.MapPatch("/{id:guid}", (Guid id, SaveDocumentTypeRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SaveDocumentTypeCommand(id, v, b.Code, b.Name, b.Symbol, b.RetentionYears, b.NumberMode, b.NumberPattern, b.ApprovalMode, b.IssuerMode, b.IssuerDepartmentId), ct))
            .WithSummary("Sửa loại (If-Match) – mã không đổi");
        types.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetDocumentTypeActiveCommand(id, v, true), ct))
            .WithSummary("Dùng lại loại (If-Match)");
        types.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetDocumentTypeActiveCommand(id, v, false), ct))
            .WithSummary("Ngừng loại (If-Match) – văn bản cũ giữ nguyên");

        var registry = api.MapResource("Document_Registry", "DOC");
        registry.MapGet("/", async ([AsParameters] RegistryParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListRegistryQuery(p.ToPageRequest(), p.Search, p.DepartmentId, p.DocumentTypeId, p.Direction, p.Urgency, p.Status, p.From,
                    p.To, p.RetentionDue ?? false, p.Unclassified ?? false, p.Unpublished ?? false, p.AssignmentsOverdue ?? false), ct)).ToOk(http))
            .WithSummary("FR-DOC-001/007 · Sổ văn bản trong phạm vi: tìm theo mã, số, tên, trích yếu, nơi gửi/nhận; lọc đơn vị, loại, hướng, độ khẩn, ngày, hạn lưu");
        registry.MapGet("/Counts", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetRegistryCountsQuery(), ct)).ToOk(http))
            .WithSummary("Số văn bản theo đơn vị và theo loại (cây lọc), chưa phân loại, đến hạn lưu");
        registry.MapGet("/{documentId:guid}", async (Guid documentId, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetRegistryEntryQuery(documentId), ct)).ToOk(http))
            .WithSummary("Một văn bản kèm thông tin đến/đi");
        registry.MapPost("/", async ([FromForm] RegistryCreateForm f, IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    var detail = new SaveDocumentDetailRequest(f.DepartmentId ?? Guid.Empty, f.DocumentTypeId ?? Guid.Empty, f.Direction ?? "", f.Number,
                        f.DocumentDate, f.ReceivedDate, f.Urgency ?? "Normal", f.Counterparty, f.Summary, f.ReplacesDocumentId);
                    return (await sender.Send(new CreateRegisteredDocumentCommand(f.Code, f.Name ?? "", f.Classification ?? "", detail, file.FileName, content,
                        f.EffectiveFrom, f.EffectiveTo), ct)).ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Document_Registry/{x.Document.Id}");
                })
            .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
            .WithMetadata(new RequestSizeLimitAttribute(maxUpload + 1024 * 1024))
            .RequirePermissionOf<CreateRegisteredDocumentCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("Tạo văn bản kèm tệp một bước (multipart: file + thông tin); mã trống → tự sinh VB-yyyyMMdd-NNN");

        // TN-12 (chốt 2026-12-10): cấu hình nơi đính kèm + tải tệp đính kèm từ biểu mẫu nghiệp vụ (tự trình / tự phát hành theo chế độ duyệt của loại).
        var profiles = api.MapResource("Document_Attachment_Profile", "DOC");
        profiles.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListAttachmentProfilesQuery(), ct)).ToOk(http))
            .WithSummary("Cấu hình các nơi đính kèm (loại văn bản, hướng, mẫu tên)");
        profiles.MapGet("/By_Context/{context}", async (string context, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new GetAttachmentProfileQuery(context), ct);
                // Chưa cấu hình là tình huống bình thường (web dùng hộp tạo văn bản đầy đủ) → 204, không báo lỗi trên trình duyệt.
                return result.IsFailure && result.Error.Code == RegistryErrors.ProfileMissing.Code ? Results.NoContent() : result.ToOk(http);
            })
            .WithSummary("Cấu hình đang dùng của một nơi đính kèm; 204 = chưa cấu hình (dùng hộp tạo văn bản đầy đủ)");
        profiles.MapPost("/", async (SaveAttachmentProfileRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SaveAttachmentProfileCommand(null, null, b), ct))
                .ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Document_Attachment_Profile/{x.Profile.Id}"))
            .WithSummary("Thêm cấu hình nơi đính kèm");
        profiles.MapPatch("/{id:guid}", (Guid id, SaveAttachmentProfileRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SaveAttachmentProfileCommand(id, v, b), ct))
            .WithSummary("Sửa cấu hình nơi đính kèm (If-Match) – nơi đính kèm không đổi");
        profiles.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetAttachmentProfileActiveCommand(id, v, true), ct))
            .WithSummary("Dùng lại cấu hình (If-Match)");
        profiles.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetAttachmentProfileActiveCommand(id, v, false), ct))
            .WithSummary("Ngừng cấu hình (If-Match) – nơi đính kèm quay về hộp tạo văn bản đầy đủ");

        registry.MapPost("/Attachment", async ([FromForm] AttachmentUploadForm f, IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new UploadAttachmentCommand(f.Context ?? "", f.Name, f.SubjectEmployeeId, f.DepartmentId, f.DocumentTypeId,
                        f.Direction, f.Number, f.DocumentDate, f.Summary, file.FileName, content), ct))
                        .ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Document_Registry/{x.Entry.Document.Id}");
                })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(maxUpload + 1024 * 1024))
            .RequirePermissionOf<UploadAttachmentCommand>()
            .WithSummary("TN-12 · Tải tệp đính kèm theo nơi đính kèm: tạo văn bản, tự trình duyệt; không cần duyệt → phát hành và cấp số ngay");

        var documents = api.MapResource("Document", "DOC");
        documents.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                [FromQuery(Name = "Department_ID")] Guid? departmentId, [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http,
                CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                var result = await sender.Send(new GetDocumentReportQuery(from, to, departmentId), ct);
                if (file is null || result.IsFailure) return result.ToOk(http);
                var document = DocumentReportDocument.Build(result.Value);
                return ReportFiles.File(http, file.Value,
                    () => http.RequestServices.GetRequiredService<Ems.BuildingBlocks.Application.Exports.ITabularDocumentWriter>()
                        .Write(document, Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv),
                    () => document, $"bao-cao-van-ban-{result.Value.From:yyyyMMdd}");
            })
            .Produces<DocumentReportDto>()
            .WithSummary("API-DOC-06 · Báo cáo văn bản theo kỳ (ngày văn bản) và phạm vi quyền: đơn vị, loại, hướng, trạng thái, giao xử lý, xác nhận đọc, hạn lưu (Format=json|csv|xlsx|pdf)");
        documents.MapPut("/{id:guid}/Detail", async (Guid id, SaveDocumentDetailRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SaveDocumentDetailCommand(id, b), ct)).ToOk(http))
            .WithSummary("Ghi thông tin đến/đi (đơn vị, loại, số, ngày, độ khẩn…) – trước khi phát hành; dùng để phân loại văn bản cũ");
        documents.MapGet("/{id:guid}/Assignments", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListAssignmentsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-DOC-003 · Việc giao xử lý của văn bản");
        documents.MapPost("/{id:guid}/Assignments", async (Guid id, CreateDocumentAssignmentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AssignDocumentCommand(id, b), ct)).ToOk(http))
            .WithSummary("FR-DOC-003 · Giao xử lý cho một nhân viên hoặc một đơn vị (thông báo người nhận)");
        documents.MapGet("/{id:guid}/Read_Requirements", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListReadRequirementsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-DOC-008 · Yêu cầu đọc và tiến độ xác nhận theo phiên bản");
        documents.MapPost("/{id:guid}/Read_Requirements", async (Guid id, RequireReadRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new RequireReadCommand(id, b), ct)).ToOk(http))
            .WithSummary("FR-DOC-008 · Yêu cầu nhân viên / đơn vị xác nhận đã đọc phiên bản mới nhất (văn bản đã phát hành)");

        var assignments = api.MapResource("Document_Assignment", "DOC");
        assignments.MapGet("/Mine", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMyAssignmentsQuery(), ct)).ToOk(http))
            .WithSummary("Văn bản giao cho tôi hoặc đơn vị của tôi");
        assignments.MapPost("/{id:guid}/Complete", async (Guid id, AssignmentResultRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CompleteAssignmentCommand(id, b.Result), ct)).ToOk(http))
            .WithSummary("Báo kết quả xử lý (người / người thuộc đơn vị được giao)");
        assignments.MapPost("/{id:guid}/Cancel", async (Guid id, DocumentReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CancelAssignmentCommand(id, b.Reason), ct)).ToOk(http))
            .WithSummary("Hủy việc đã giao (có lý do)");

        var reads = api.MapResource("Document_Read_Requirement", "DOC");
        reads.MapGet("/Mine", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMyReadsQuery(), ct)).ToOk(http))
            .WithSummary("Văn bản tôi cần đọc và xác nhận");
        reads.MapPost("/{id:guid}/Cancel", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CancelReadRequirementCommand(id), ct)).ToOk(http))
            .WithSummary("Hủy yêu cầu đọc");
    }
}

internal sealed class RegistryParameters : PageQueryParameters
{
    [FromQuery(Name = "Department_ID")] public Guid? DepartmentId { get; init; }
    [FromQuery(Name = "Document_Type_ID")] public Guid? DocumentTypeId { get; init; }
    [FromQuery(Name = "Direction")] public DocumentDetailDirection? Direction { get; init; }
    [FromQuery(Name = "Urgency")] public DocumentDetailUrgency? Urgency { get; init; }
    [FromQuery(Name = "Status")] public DocumentStatus? Status { get; init; }
    [FromQuery(Name = "From")] public DateOnly? From { get; init; }
    [FromQuery(Name = "To")] public DateOnly? To { get; init; }
    [FromQuery(Name = "Retention_Due")] public bool? RetentionDue { get; init; }
    [FromQuery(Name = "Unclassified")] public bool? Unclassified { get; init; }
    /// <summary>Đã soát xét hoặc đã ký, chưa phát hành.</summary>
    [FromQuery(Name = "Unpublished")] public bool? Unpublished { get; init; }
    /// <summary>Có việc giao đang mở đã quá hạn.</summary>
    [FromQuery(Name = "Assignments_Overdue")] public bool? AssignmentsOverdue { get; init; }
}

/// <summary>Trường biểu mẫu của lệnh tạo văn bản kèm tệp.</summary>
internal sealed class AttachmentUploadForm
{
    [FromForm(Name = "context")] public string? Context { get; init; }
    [FromForm(Name = "name")] public string? Name { get; init; }
    [FromForm(Name = "subjectEmployeeId")] public Guid? SubjectEmployeeId { get; init; }
    [FromForm(Name = "departmentId")] public Guid? DepartmentId { get; init; }
    [FromForm(Name = "documentTypeId")] public Guid? DocumentTypeId { get; init; }
    [FromForm(Name = "direction")] public string? Direction { get; init; }
    [FromForm(Name = "number")] public string? Number { get; init; }
    [FromForm(Name = "documentDate")] public DateOnly? DocumentDate { get; init; }
    [FromForm(Name = "summary")] public string? Summary { get; init; }
}

internal sealed class RegistryCreateForm
{
    [FromForm(Name = "code")] public string? Code { get; init; }
    [FromForm(Name = "name")] public string? Name { get; init; }
    [FromForm(Name = "classification")] public string? Classification { get; init; }
    [FromForm(Name = "departmentId")] public Guid? DepartmentId { get; init; }
    [FromForm(Name = "documentTypeId")] public Guid? DocumentTypeId { get; init; }
    [FromForm(Name = "direction")] public string? Direction { get; init; }
    [FromForm(Name = "number")] public string? Number { get; init; }
    [FromForm(Name = "documentDate")] public DateOnly? DocumentDate { get; init; }
    [FromForm(Name = "receivedDate")] public DateOnly? ReceivedDate { get; init; }
    [FromForm(Name = "urgency")] public string? Urgency { get; init; }
    [FromForm(Name = "counterparty")] public string? Counterparty { get; init; }
    [FromForm(Name = "replacesDocumentId")] public Guid? ReplacesDocumentId { get; init; }
    [FromForm(Name = "summary")] public string? Summary { get; init; }
    [FromForm(Name = "effectiveFrom")] public DateOnly? EffectiveFrom { get; init; }
    [FromForm(Name = "effectiveTo")] public DateOnly? EffectiveTo { get; init; }
}

/// <summary>Worker: chuyển lưu trữ văn bản hết hạn lưu (từng công ty một scope) – FR-DOC-007, chốt 2026-11-14.</summary>
internal sealed class DocumentRetentionJob(Ems.Modules.Organization.Contracts.IOrganizationModuleApi organization,
    Microsoft.Extensions.DependencyInjection.IServiceScopeFactory scopes, Microsoft.Extensions.Options.IOptions<DocumentRetentionOptions> options,
    Microsoft.Extensions.Logging.ILogger<DocumentRetentionJob> logger)
    : Ems.BuildingBlocks.Infrastructure.Jobs.IScheduledJob
{
    public string Name => "DOC.RetentionArchive";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return;
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, companyId) =>
        {
            var archiver = (RetentionArchiver)scope.ServiceProvider.GetService(typeof(RetentionArchiver))!;
            await archiver.RunAsync(cancellationToken);
        }, cancellationToken);
    }
}
