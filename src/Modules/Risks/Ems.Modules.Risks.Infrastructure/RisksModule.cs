using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Risks.Application;
using Ems.Modules.Risks.Application.Actions;
using Ems.Modules.Risks.Application.Incidents;
using Ems.Modules.Risks.Application.Registers;
using Ems.Modules.Risks.Application.Reports;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Risks.Domain;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Risks.Infrastructure
{
    /// <summary>RSK · Rủi ro, sự cố, khắc phục. Endpoint theo danh mục API-RSK (sổ 06) và tài nguyên đi kèm (UI-RSK-01..03).</summary>
    public sealed class RisksModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "RSK";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.RisksDbContext>(configuration, Persistence.RisksDbContext.SchemaName);
            services.AddDataCorrection<Persistence.RisksDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<IRisksDbContext>(sp => sp.GetRequiredService<Persistence.RisksDbContext>());
            services.AddRisksApplication();
            services.AddOptions<RiskOptions>().Bind(configuration.GetSection(RiskOptions.SectionName));
        }

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var risks = api.MapResource("Risk", "RSK");
            risks.MapGet("/", async ([AsParameters] RiskListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListRisksQuery(p.ToPageRequest(), p.Status, p.OwnerUserId, p.ReviewDue == true, p.Search), ct)).ToOk(http))
                .WithSummary("API-RSK-01 · Sổ rủi ro trong phạm vi quyền (ReviewDue=true: đến hạn xem lại)");
            risks.MapPost("/", async (CreateRiskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateRiskCommand(b.Code, b.Name, b.OwnerUserId, b.Context, b.Cause, b.Consequence), ct))
                    .ToCreated(http, x => $"{Prefix}/Risk/{x.Risk.Id}"))
                .WithSummary("API-RSK-02 · Nhận diện rủi ro: bối cảnh, nguyên nhân, hậu quả, chủ sở hữu (FR-RSK-001)");
            risks.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                    [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetRiskReportQuery(from, to), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    if (file is not { } f) return Results.Ok(result.Value);
                    var document = RiskReportDocument.Build(result.Value);
                    return ReportFiles.File(http, f, () => RiskReportDocument.Csv(document), () => document, $"bao-cao-rui-ro-{to:yyyyMMdd}");
                })
                .Produces<RiskReportDto>()
                .WithSummary("API-RSK-06 · Sổ rủi ro theo mức, vượt ngưỡng chưa có quyết định, đến hạn xem lại, sự cố, hành động, chi phí (Format=json|csv|xlsx|pdf)");
            risks.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetRiskQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-RSK-03 · Chi tiết: đánh giá, quyết định, liên kết, sự cố, hành động");
            risks.MapPatch("/{id:guid}", (Guid id, UpdateRiskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateRiskCommand(id, v, b.Name, b.OwnerUserId, b.Context, b.Cause, b.Consequence), ct))
                .WithSummary("API-RSK-04 · Cập nhật (If-Match)");
            risks.MapPost("/{id:guid}/Assessment", (Guid id, AssessRiskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new AssessRiskCommand(id, v, b.Likelihood, b.Impact), ct))
                .WithSummary("FR-RSK-002 · Đánh giá theo phiên bản tiêu chí hiện hành – chỉ thêm (If-Match)");
            risks.MapPost("/{id:guid}/Submit", (Guid id, SubmitRiskDecisionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAcceptedAsync(http, v => new SubmitRiskDecisionCommand(id, v, b.Decision, b.Note, b.NextReviewDate), WorkflowLocation, ct))
                .WithSummary("API-RSK-05 · Trình quyết định chấp nhận (ngày xem lại) hoặc xử lý (kèm hành động nháp) qua SYS (202, If-Match)");
            risks.MapPost("/{id:guid}/Follow_Up", (Guid id, RiskFollowUpRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new FollowUpRiskCommand(id, v, b.Note, b.NextReviewDate), ct))
                .WithSummary("AC15 · Đánh giá còn lại và lịch theo dõi sau khi hành động đạt hiệu quả (If-Match)");
            risks.MapPost("/{id:guid}/Close", (Guid id, RiskReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CloseRiskCommand(id, v, b.Reason), ct))
                .WithSummary("Đóng rủi ro có lý do – không còn hành động mở (If-Match)");
            risks.MapPost("/{id:guid}/Link", async (Guid id, AddRiskLinkRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AddRiskLinkCommand(id, b.SourceType, b.SourceId), ct)).ToOk(http))
                .WithSummary("FR-RSK-001 · Liên kết quy trình, thiết bị, dự án, đơn vị");
            risks.MapPost("/{id:guid}/Incident", async (Guid id, LinkIncidentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new LinkRiskIncidentCommand(id, b.IncidentId), ct)).ToOk(http))
                .WithSummary("NV-07, FR-RSK-004 · Liên kết sự cố (nhiều–nhiều)");

            var links = api.MapResource("Risk_Link", "RSK");
            links.MapPost("/{id:guid}/Remove", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RemoveRiskLinkCommand(id), ct)).ToOk(http))
                .WithSummary("Gỡ liên kết");
            var riskIncidents = api.MapResource("Risk_Incident", "RSK");
            riskIncidents.MapPost("/{id:guid}/Remove", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new UnlinkRiskIncidentCommand(id), ct)).ToOk(http))
                .WithSummary("Gỡ liên kết rủi ro – sự cố");

            var incidents = api.MapResource("Incident", "RSK");
            incidents.MapGet("/", async ([AsParameters] IncidentListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListIncidentsQuery(p.ToPageRequest(), p.Status, p.CaseId, p.EquipmentId, p.Search, p.OccurredFrom), ct)).ToOk(http))
                .WithSummary("UI-RSK-02 · Sự cố trong phạm vi quyền (sự cố từ hồ sơ khiếu nại hạn chế chỉ người xem được hồ sơ)");
            incidents.MapPost("/", async (CreateIncidentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateIncidentCommand(b.EquipmentId, b.CaseId, b.OccurredAt, b.Description, b.Impact, b.InitialResponse), ct))
                    .ToCreated(http, x => $"{Prefix}/Incident/{x.Incident.Id}"))
                .WithSummary("FR-RSK-004 · Ghi nhận sự cố: sự việc, ảnh hưởng, phản ứng ban đầu; từ hồ sơ khiếu nại đang xử lý (SQ10)");
            incidents.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetIncidentQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết sự cố, phân tích, rủi ro và hành động liên kết");
            incidents.MapPatch("/{id:guid}", (Guid id, UpdateIncidentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateIncidentCommand(id, v, b.OccurredAt, b.Description, b.Impact, b.InitialResponse), ct))
                .WithSummary("Sửa nội dung khi chưa trình phân tích (If-Match)");
            incidents.MapPost("/{id:guid}/Investigate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new InvestigateIncidentCommand(id, v), ct))
                .WithSummary("Bắt đầu điều tra (If-Match)");
            incidents.MapPost("/{id:guid}/Submit_Analysis", (Guid id, SubmitAnalysisRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SubmitIncidentAnalysisCommand(id, v, b.RootCause, b.Conclusion), ct))
                .WithSummary("FR-RSK-005 · Trình phân tích nguyên nhân gốc, kết luận (cần bằng chứng DOC) (If-Match)");
            incidents.MapPost("/{id:guid}/Confirm", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ConfirmIncidentAnalysisCommand(id, v), ct))
                .WithSummary("FR-RSK-005 · Xác nhận phân tích – người có quyền, khác người phân tích (If-Match)");
            incidents.MapPost("/{id:guid}/Return", (Guid id, RiskReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReturnIncidentAnalysisCommand(id, v, b.Reason), ct))
                .WithSummary("Trả lại phân tích có lý do (If-Match)");
            incidents.MapPost("/{id:guid}/Close", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CloseIncidentCommand(id, v), ct))
                .WithSummary("Đóng sự cố đã xác nhận phân tích – hành động chưa đạt vẫn theo dõi (AC07) (If-Match)");
            incidents.MapPost("/{id:guid}/Cancel", (Guid id, RiskReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelIncidentCommand(id, v, b.Reason), ct))
                .WithSummary("Hủy sự cố ghi nhầm (chỉ khi mới ghi nhận, có lý do) (If-Match)");

            var actions = api.MapResource("Corrective_Action", "RSK");
            actions.MapGet("/", async ([AsParameters] ActionListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListCorrectiveActionsQuery(p.ToPageRequest(), p.Status, p.RiskId, p.IncidentId, p.Mine == true,
                        p.Overdue == true, p.Search), ct)).ToOk(http))
                .WithSummary("UI-RSK-03 · Hành động khắc phục (Mine=true: của tôi; Overdue=true: quá hạn)");
            actions.MapPost("/", async (CreateCorrectiveActionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateCorrectiveActionCommand(b.RiskId, b.IncidentId, b.ProjectTaskId, b.OwnerUserId, b.DueDate, b.Title,
                        b.Description, b.EstimatedCost, b.CurrencyCode), ct)).ToCreated(http, x => $"{Prefix}/Corrective_Action/{x.Action.Id}"))
                .WithSummary("FR-RSK-003 · Lập hành động nháp: người thực hiện, hạn, chi phí; giao công việc dự án (PRJ)");
            actions.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetCorrectiveActionQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết hành động");
            actions.MapPatch("/{id:guid}", (Guid id, UpdateCorrectiveActionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateCorrectiveActionCommand(id, v, b.ProjectTaskId, b.OwnerUserId, b.DueDate, b.Title,
                        b.Description, b.EstimatedCost, b.CurrencyCode), ct))
                .WithSummary("Sửa hành động nháp (If-Match)");
            actions.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitCorrectiveActionCommand(id), ct)))
                .WithSummary("Trình SYS hành động của sự cố không gắn rủi ro (202)");
            actions.MapPost("/{id:guid}/Start", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new StartCorrectiveActionCommand(id, v), ct))
                .WithSummary("Chủ trì bắt đầu thực hiện (If-Match)");
            actions.MapPost("/{id:guid}/Complete", (Guid id, CompleteCorrectiveActionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CompleteCorrectiveActionCommand(id, v, b.Note, b.ActualCost, b.CurrencyCode), ct))
                .WithSummary("FR-RSK-006 · Chủ trì báo hoàn thành kèm bằng chứng DOC (If-Match)");
            actions.MapPost("/{id:guid}/Verify", (Guid id, VerifyCorrectiveActionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new VerifyCorrectiveActionCommand(id, v, b.Effective, b.Result, b.NewDueDate), ct))
                .WithSummary("FR-RSK-006, BR-RSK-01 · Kiểm tra hiệu quả (khác chủ trì): đạt → đóng; chưa đạt → thực hiện lại (If-Match)");
            actions.MapPost("/{id:guid}/Reschedule", (Guid id, RescheduleCorrectiveActionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new RescheduleCorrectiveActionCommand(id, v, b.DueDate, b.Reason), ct))
                .WithSummary("Đổi hạn có lý do (If-Match)");
            actions.MapPost("/{id:guid}/Cancel", (Guid id, RiskReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelCorrectiveActionCommand(id, v, b.Reason), ct))
                .WithSummary("Hủy hành động có lý do (If-Match)");
        }

        private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, WorkflowLocation);

        private static string WorkflowLocation(WorkflowInstanceDto x) => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}";
    }

    internal sealed class RiskListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public RiskStatus? Status { get; set; }
        [FromQuery(Name = "Owner_User_ID")] public Guid? OwnerUserId { get; set; }
        [FromQuery(Name = "ReviewDue")] public bool? ReviewDue { get; set; }
    }

    internal sealed class IncidentListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public IncidentStatus? Status { get; set; }
        [FromQuery(Name = "Case_ID")] public Guid? CaseId { get; set; }
        [FromQuery(Name = "Equipment_ID")] public Guid? EquipmentId { get; set; }
        [FromQuery(Name = "Occurred_From")] public DateOnly? OccurredFrom { get; set; }
    }

    internal sealed class ActionListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public CorrectiveActionStatus? Status { get; set; }
        [FromQuery(Name = "Risk_ID")] public Guid? RiskId { get; set; }
        [FromQuery(Name = "Incident_ID")] public Guid? IncidentId { get; set; }
        [FromQuery(Name = "Mine")] public bool? Mine { get; set; }
        [FromQuery(Name = "Overdue")] public bool? Overdue { get; set; }
    }
}

namespace Ems.Modules.Risks.Infrastructure.Persistence
{
    /// <summary>Schema Risk (RSK): rủi ro, đánh giá, sự cố, hành động (+ 4 bảng mở rộng).</summary>
    public sealed class RisksDbContext(DbContextOptions<RisksDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), IRisksDbContext
    {
        public const string SchemaName = "Risk";

        public override string Schema => SchemaName;

        public DbSet<Risk> Risks => Set<Risk>();
        public DbSet<RiskAssessment> RiskAssessments => Set<RiskAssessment>();
        public DbSet<RiskReview> RiskReviews => Set<RiskReview>();
        public DbSet<RiskLink> RiskLinks => Set<RiskLink>();
        public DbSet<RiskIncident> RiskIncidents => Set<RiskIncident>();
        public DbSet<Incident> Incidents => Set<Incident>();
        public DbSet<CorrectiveAction> CorrectiveActions => Set<CorrectiveAction>();
        public DbSet<CorrectiveActionDetail> CorrectiveActionDetails => Set<CorrectiveActionDetail>();

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(RisksDbContext).Assembly);
    }

    public sealed class RisksDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<RisksDbContext>
    {
        protected override string Schema => RisksDbContext.SchemaName;

        protected override RisksDbContext Create(DbContextOptions<RisksDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class CorrectiveActionDetailConfiguration
    {
        // Bảng chi tiết 1–1 với hành động.
        partial void ConfigureCustom(EntityTypeBuilder<CorrectiveActionDetail> builder) =>
            builder.HasCompanyUniqueIndex(nameof(CorrectiveActionDetail.CorrectiveActionId));
    }

    internal sealed partial class RiskLinkConfiguration
    {
        // PRJ đọc rủi ro theo dự án; tra liên kết theo nguồn.
        partial void ConfigureCustom(EntityTypeBuilder<RiskLink> builder) => builder.HasIndex(x => new { x.SourceType, x.SourceId });
    }
}
