using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Security;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Cases.Application;
using Ems.Modules.Cases.Application.Policies;
using Ems.Modules.Cases.Application.Portal;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Cases.Application.Reports;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Cases.Infrastructure
{
    /// <summary>CASE · Yêu cầu, khiếu nại và SLA. Endpoint theo danh mục API-CASE (sổ 06) và tài nguyên đi kèm (UI-CASE-01..03).</summary>
    public sealed class CasesModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "CASE";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.CasesDbContext>(configuration, Persistence.CasesDbContext.SchemaName);
            services.AddDataCorrection<Persistence.CasesDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<ICasesDbContext>(sp => sp.GetRequiredService<Persistence.CasesDbContext>());
            services.AddCasesApplication();
            services.AddOptions<CaseOptions>().Bind(configuration.GetSection(CaseOptions.SectionName));
            services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, CaseClosedForCustomerHandler>(); // B4
            services.AddScoped<Ems.BuildingBlocks.Infrastructure.Jobs.IScheduledJob, CaseSlaAlertJob>(); // C14
        }

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var cases = api.MapResource("Case", "CASE");
            cases.MapGet("/", async ([AsParameters] CaseListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListCasesQuery(p.ToPageRequest(), p.Status, p.Type, p.Priority, p.Mine == true, p.Search, p.OpenOnly == true), ct)).ToOk(http))
                .WithSummary("API-CASE-01 · Hồ sơ trong phạm vi quyền (Mine=true: hàng đợi của tôi – UI-CASE-02); hồ sơ hạn chế chỉ người tham gia/quyền riêng");
            cases.MapPost("/", async (CreateCaseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateCaseCommand(b.CustomerId, b.Type, b.Priority, b.Classification, b.Content), ct))
                    .ToCreated(http, x => $"{Prefix}/Case/{x.Case.Id}"))
                .WithSummary("API-CASE-02 · Hồ sơ nháp: nội bộ (nhân viên tự gửi) hoặc bên ngoài (ghi nhận thay khách hàng)");
            cases.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                    [FromQuery(Name = "Type")] string? type, [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetCaseReportQuery(from, to, type), ct);
                    if (file is null || result.IsFailure) return result.ToOk(http);
                    var document = CaseReportDocument.Build(result.Value);
                    return ReportFiles.File(http, file.Value,
                        () => http.RequestServices.GetRequiredService<Ems.BuildingBlocks.Application.Exports.ITabularDocumentWriter>()
                            .Write(document, Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv),
                        () => document, $"bao-cao-khieu-nai-{result.Value.From:yyyyMMdd}");
                })
                .Produces<CaseReportDto>()
                .WithSummary("API-CASE-06 · Thời gian, quá hạn do đơn vị, thời gian chờ người gửi, nguyên nhân, mức hài lòng (Format=json|csv|xlsx|pdf)");
            cases.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetCaseQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-CASE-03 · Chi tiết (người gửi chỉ thấy phần công khai), SLA, liên kết, đánh giá");
            cases.MapPatch("/{id:guid}", (Guid id, UpdateCaseDraftRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateCaseDraftCommand(id, v, b.Type, b.Priority, b.Classification, b.Content), ct))
                .WithSummary("API-CASE-04 · Sửa hồ sơ nháp (If-Match)");
            cases.MapPost("/{id:guid}/Receive", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReceiveCaseCommand(id, v), ct))
                .WithSummary("FR-CASE-001 · Gửi/tiếp nhận hồ sơ nháp – bắt đầu SLA (If-Match); hồ sơ khách hàng gửi qua cổng: người có quyền ghi nhận tiếp nhận");
            cases.MapPost("/{id:guid}/Receive_Portal", (Guid id, ReceiveCaseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReceiveCaseCommand(id, v, b.Type, b.Priority, b.Classification), ct))
                .WithSummary("Cổng EXT · Tiếp nhận hồ sơ khách hàng gửi qua cổng, chỉnh loại/ưu tiên/bảo mật trước khi bắt đầu SLA (If-Match)");
            cases.MapPost("/{id:guid}/Attachment", async (Guid id, IFormFile file, [FromForm(Name = "visibility")] string? visibility, ISender sender,
                    HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new UploadCaseAttachmentCommand(id, file.FileName, content, visibility), ct)).ToOk(http);
                })
                .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
                .WithMetadata(new RequestSizeLimitAttribute(30L * 1024 * 1024))
                .RequirePermissionOf<UploadCaseAttachmentCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
                .WithSummary("FR-CASE-001/005 · Tải tệp vào hồ sơ chưa đóng (multipart: file, visibility Public/Internal; người gửi luôn Public)");
            cases.MapPost("/{id:guid}/Classify", (Guid id, ClassifyCaseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ClassifyCaseCommand(id, v, b.Type, b.Priority, b.Classification, b.Reason), ct))
                .WithSummary("FR-CASE-002/004 · Phân loại, ưu tiên, bảo mật (lý do; đổi ưu tiên có lịch sử SLA)");
            cases.MapPost("/{id:guid}/Assign", (Guid id, AssignCaseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new AssignCaseCommand(id, v, b.OwnerEmployeeId, b.Reason), ct))
                .WithSummary("FR-CASE-003 · Giao/đổi chủ trì (đổi phải có lý do)");
            cases.MapPost("/{id:guid}/Participant", async (Guid id, AddParticipantRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AddCaseParticipantCommand(id, b.EmployeeId), ct)).ToOk(http))
                .WithSummary("FR-CASE-003 · Thêm người phối hợp");
            cases.MapPost("/{id:guid}/Activity", async (Guid id, AddCaseActivityRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AddCaseActivityCommand(id, b.Type, b.Content), ct)).ToOk(http))
                .WithSummary("FR-CASE-005 · Trao đổi công khai (Message) hoặc ghi chú nội bộ (Note)");
            cases.MapPost("/{id:guid}/Request_Info", (Guid id, CaseTextRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new RequestCaseInfoCommand(id, v, b.Content), ct))
                .WithSummary("AC07 · Yêu cầu bổ sung – dừng SLA nếu chính sách cho phép (If-Match)");
            cases.MapPost("/{id:guid}/Supplement", (Guid id, CaseTextRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SupplementCaseCommand(id, v, b.Content), ct))
                .WithSummary("Gửi bổ sung (người gửi; hoặc ghi thay khách hàng) – SLA chạy lại (If-Match)");
            cases.MapPost("/{id:guid}/Continue", (Guid id, CaseTextRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ContinueCaseCommand(id, v, b.Content), ct))
                .WithSummary("Tiếp tục xử lý không chờ bổ sung (lý do, If-Match)");
            cases.MapPost("/{id:guid}/Submit", (Guid id, CaseTextRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAcceptedAsync(http, v => new SubmitCaseResolutionCommand(id, v, b.Content), WorkflowLocation, ct))
                .WithSummary("API-CASE-05 · Trình kết quả xử lý qua SYS (202, If-Match)");
            cases.MapPost("/{id:guid}/Close", async (Guid id, CaseTextRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    var version = ETag.ReadIfMatch(http.Request);
                    if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
                    return (await sender.Send(new CloseCaseCommand(id, version.Value, b.Content), ct)).ToOkWithETag(http);
                })
                .WithSummary("API-CASE-07 · Đóng theo kết quả đã duyệt kèm phản hồi (If-Match); khách hàng → đợt email nháp EML");
            cases.MapPost("/{id:guid}/Reopen", (Guid id, CaseTextRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReopenCaseCommand(id, v, b.Content), ct))
                .WithSummary("API-CASE-08 · Mở lại cùng hồ sơ có lý do, giữ lịch sử (If-Match)");
            cases.MapPost("/{id:guid}/Link", async (Guid id, AddCaseLinkRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AddCaseLinkCommand(id, b.SourceType, b.SourceId, b.Role), ct)).ToOk(http))
                .WithSummary("FR-CASE-007 · Liên kết yêu cầu ở phân hệ gốc (một nguồn chỉ phát sinh một hồ sơ đang mở)");
            cases.MapPost("/{id:guid}/Feedback", async (Guid id, CaseFeedbackRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RecordCaseFeedbackCommand(id, b.CauseCategory, b.Satisfaction, b.Note), ct)).ToOk(http))
                .WithSummary("FR-CASE-008 · Nguyên nhân (bên xử lý), mức hài lòng (người gửi/bên xử lý) sau khi đóng");

            var participants = api.MapResource("Case_Participant", "CASE");
            participants.MapPost("/{id:guid}/Remove", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RemoveCaseParticipantCommand(id), ct)).ToOk(http))
                .WithSummary("Gỡ người phối hợp");

            api.MapResource("Case_Attachment", "CASE").MapGet("/{id:guid}/Download", async (Guid id, ISender sender, HttpContext http,
                    CancellationToken ct) => File(http, await sender.Send(new GetCaseAttachmentFileQuery(id), ct)))
                .WithSummary("Tải tệp của hồ sơ (tệp nội bộ cần quyền xem ghi chú nội bộ; người gửi chỉ tệp công khai)");

            MapPortal(api);

            var links = api.MapResource("Case_Link", "CASE");
            links.MapPost("/{id:guid}/Remove", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RemoveCaseLinkCommand(id), ct)).ToOk(http))
                .WithSummary("Gỡ liên kết");

            var policies = api.MapResource("SLA_Policy", "CASE");
            policies.MapGet("/", async ([FromQuery(Name = "Code")] string? code, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListSlaPoliciesQuery(code), ct)).ToOk(http))
                .WithSummary("NV-09 · Chính sách SLA và các phiên bản");
            policies.MapPost("/", async (SaveSlaPolicyRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateSlaPolicyCommand(b.Code, b.ResponseMinutes, b.ResolutionMinutes, b.CalendarDefinition, b.PauseStates), ct))
                    .ToCreated(http, _ => $"{Prefix}/SLA_Policy"))
                .WithSummary("Lập chính sách/phiên bản mới (nháp): lịch làm việc, trạng thái được dừng");
            policies.MapPatch("/{id:guid}", (Guid id, SaveSlaPolicyRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateSlaPolicyCommand(id, v, b.ResponseMinutes, b.ResolutionMinutes, b.CalendarDefinition,
                        b.PauseStates), ct))
                .WithSummary("Sửa phiên bản nháp (If-Match)");
            policies.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitSlaPolicyCommand(id), ct)))
                .WithSummary("Trình duyệt phiên bản chính sách qua SYS (202)");
        }

        /// <summary>Cổng EXT (chốt 2026-11-14): chỉ phần công khai hồ sơ của chính tổ chức người liên hệ.</summary>
        private static void MapPortal(IEndpointRouteBuilder api)
        {
            var portal = api.MapResource("Portal", "CASE");
            portal.MapGet("/Case", async ([FromQuery(Name = "Status")] CaseStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListPortalCasesQuery(status), ct)).ToOk(http))
                .WithSummary("Cổng EXT · Hồ sơ của tổ chức (hồ sơ hạn chế chỉ hồ sơ mình gửi)");
            portal.MapGet("/Case/Options", async (ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetPortalCaseOptionsQuery(), ct)).ToOk(http))
                .WithSummary("Cổng EXT · Loại hồ sơ được gửi");
            portal.MapPost("/Case", async (CreatePortalCaseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreatePortalCaseCommand(b.Type, b.Content), ct)).ToCreated(http, x => $"{Prefix}/Portal/Case/{x.Id}"))
                .WithSummary("Cổng EXT · Gửi hồ sơ (bên xử lý tiếp nhận mới bắt đầu SLA)");
            portal.MapGet("/Case/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetPortalCaseQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Cổng EXT · Chi tiết phần công khai: trao đổi, tệp, đánh giá");
            portal.MapPost("/Case/{id:guid}/Message", (Guid id, CaseTextRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new AddPortalMessageCommand(id, v, b.Content), ct))
                .WithSummary("Cổng EXT · Gửi trao đổi/bổ sung khi hồ sơ chưa đóng (If-Match); đang chờ bổ sung → tiếp tục xử lý");
            portal.MapPost("/Case/{id:guid}/Attachment", async (Guid id, IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new UploadPortalAttachmentCommand(id, file.FileName, content), ct)).ToOk(http);
                })
                .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
                .WithMetadata(new RequestSizeLimitAttribute(30L * 1024 * 1024))
                .RequirePermissionOf<UploadPortalAttachmentCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
                .WithSummary("Cổng EXT · Gửi tệp vào hồ sơ chưa đóng (multipart: file)");
            portal.MapGet("/Case_Attachment/{id:guid}/Download", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    File(http, await sender.Send(new GetPortalAttachmentFileQuery(id), ct)))
                .WithSummary("Cổng EXT · Tải tệp công khai của hồ sơ");
            portal.MapPost("/Case/{id:guid}/Feedback", async (Guid id, PortalFeedbackRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RecordPortalFeedbackCommand(id, b.Satisfaction, b.Note), ct)).ToOk(http))
                .WithSummary("Cổng EXT · Đánh giá hài lòng sau khi đóng");
        }

        private static IResult File(HttpContext http, Result<Ems.Modules.Documents.Contracts.DocumentFileContent> result)
        {
            if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(result.Value.Content, result.Value.MimeType, result.Value.FileName);
        }

        private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, WorkflowLocation);

        private static string WorkflowLocation(WorkflowInstanceDto x) => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}";
    }

    internal sealed class CaseListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public CaseStatus? Status { get; set; }
        [FromQuery(Name = "Type")] public string? Type { get; set; }
        [FromQuery(Name = "Priority")] public string? Priority { get; set; }
        [FromQuery(Name = "Mine")] public bool? Mine { get; set; }
        /// <summary>Chỉ hồ sơ đang mở (Received, In_Progress, Waiting_Info, Pending_Approval) – thẻ trang chủ.</summary>
        [FromQuery(Name = "Open_Only")] public bool? OpenOnly { get; set; }
    }
}

namespace Ems.Modules.Cases.Infrastructure.Persistence
{
    /// <summary>Schema Service (CASE): hồ sơ, trao đổi, chính sách và sự kiện SLA (+ 4 bảng mở rộng).</summary>
    public sealed class CasesDbContext(DbContextOptions<CasesDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), ICasesDbContext
    {
        public const string SchemaName = "Service";

        public override string Schema => SchemaName;

        public DbSet<Case> Cases => Set<Case>();
        public DbSet<CaseActivity> CaseActivities => Set<CaseActivity>();
        public DbSet<CaseParticipant> CaseParticipants => Set<CaseParticipant>();
        public DbSet<CaseLink> CaseLinks => Set<CaseLink>();
        public DbSet<CaseFeedback> CaseFeedbacks => Set<CaseFeedback>();
        public DbSet<SLAPolicy> SLAPolicies => Set<SLAPolicy>();
        public DbSet<SLAPolicyState> SLAPolicyStates => Set<SLAPolicyState>();
        public DbSet<SLAEvent> SLAEvents => Set<SLAEvent>();
        public DbSet<CaseAttachment> CaseAttachments => Set<CaseAttachment>();

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(CasesDbContext).Assembly);
    }

    public sealed class CasesDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<CasesDbContext>
    {
        protected override string Schema => CasesDbContext.SchemaName;

        protected override CasesDbContext Create(DbContextOptions<CasesDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class CaseConfiguration
    {
        // Số hồ sơ tự sinh duy nhất trong công ty (hai lệnh tạo song song cùng số → một bên 409).
        partial void ConfigureCustom(EntityTypeBuilder<Case> builder)
        {
            builder.HasCompanyUniqueIndex(nameof(Case.Number));
            // Hồ sơ đang mở theo trạng thái (danh sách, trang chủ) – tối ưu 2026-11-29.
            builder.HasIndex(x => new { x.CompanyId, x.Status });
        }
    }

    internal sealed partial class SLAPolicyStateConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<SLAPolicyState> builder) => builder.HasCompanyUniqueIndex(nameof(SLAPolicyState.SLAPolicyId));
    }

    internal sealed partial class CaseLinkConfiguration
    {
        // FR-CASE-007: tra nhanh hồ sơ theo nguồn.
        partial void ConfigureCustom(EntityTypeBuilder<CaseLink> builder) => builder.HasIndex(x => new { x.SourceType, x.SourceId });
    }
}
