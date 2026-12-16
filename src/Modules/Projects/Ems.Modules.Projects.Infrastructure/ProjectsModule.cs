using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Projects.Application;
using Ems.Modules.Projects.Application.Plans;
using Ems.Modules.Projects.Application.Reports;
using Ems.Modules.Projects.Application.Tasks;
using Ems.Modules.Projects.Application.Timesheets;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Projects.Infrastructure
{
    /// <summary>PRJ · Dự án, đề án. Endpoint theo danh mục API-PRJ (sổ 06) và các tài nguyên đi kèm (UI-PRJ-01..03).</summary>
    public sealed class ProjectsModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "PRJ";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.ProjectsDbContext>(configuration, Persistence.ProjectsDbContext.SchemaName);
            services.AddDataCorrection<Persistence.ProjectsDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<IProjectsDbContext>(sp => sp.GetRequiredService<Persistence.ProjectsDbContext>());
            services.AddProjectsApplication();
        }

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var projects = api.MapResource("Project", "PRJ");
            projects.MapGet("/", async ([AsParameters] ProjectListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListProjectsQuery(p.ToPageRequest(), p.Search, p.Status), ct)).ToOk(http))
                .WithSummary("API-PRJ-01 · Danh mục dự án trong phạm vi quyền");
            projects.MapPost("/", async (CreateProjectRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateProjectCommand(b.Code, b.Name, b.OwnerUserId, b.Plan), ct))
                    .ToCreated(http, x => $"{Prefix}/Project/{x.Project.Id}"))
                .WithSummary("API-PRJ-02 · Đề xuất (nháp): mục tiêu, phạm vi, đầu ra, chủ trì, kinh phí, mốc – kế hoạch nháp phiên bản 1");
            projects.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                    [FromQuery(Name = "Project_ID")] Guid? projectId, [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetProjectReportQuery(from, to, projectId), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    if (file is not { } f) return Results.Ok(result.Value);
                    var document = await ProjectReportDocument.BuildAsync(result.Value, http.RequestServices.GetServices<IExportNameLookup>(), ct);
                    return ReportFiles.File(http, f, () => ProjectReportDocument.Csv(document), () => document,
                        $"bao-cao-tien-do-du-an-{to:yyyyMMdd}");
                })
                .Produces<ProjectProgressReportDto>()
                .WithSummary("API-PRJ-06 · Tiến độ, quá hạn, mốc, vướng mắc, tải nguồn lực (ghi thời điểm lập và cơ sở tính %; Format=json|csv|xlsx|pdf)");
            projects.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetProjectQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-PRJ-03 · Chi tiết: kế hoạch đang hiệu lực, bản đang soạn/trình, mốc");
            projects.MapPatch("/{id:guid}", (Guid id, UpdateProjectRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateProjectCommand(id, v, b.Name, b.OwnerUserId), ct))
                .WithSummary("API-PRJ-04 · Sửa tên; chủ trì chỉ khi còn là đề xuất (If-Match)");
            projects.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelProjectCommand(id, v), ct))
                .WithSummary("Hủy đề xuất chưa duyệt (If-Match)");
            projects.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitProjectCommand(id), ct)))
                .WithSummary("API-PRJ-05 · Trình kế hoạch đang soạn qua SYS (202): bản 1 = đề xuất, bản sau = thay đổi phạm vi/thời hạn/kinh phí");
            projects.MapPost("/{id:guid}/Close", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAcceptedAsync(http, v => new SubmitProjectClosureCommand(id, v), WorkflowLocation, ct))
                .WithSummary("FR-PRJ-007 · Trình đóng dự án qua SYS (202, If-Match) khi mọi mốc đã nghiệm thu, không còn công việc/hành động khắc phục đang mở (C13)");
            projects.MapGet("/{id:guid}/Baseline", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListBaselinesQuery(id), ct)).ToOk(http))
                .WithSummary("FR-PRJ-005 · Các phiên bản kế hoạch (kế hoạch gốc giữ nguyên)");
            projects.MapPost("/{id:guid}/Baseline", async (Guid id, SavePlanRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateBaselineChangeCommand(id, b), ct)).ToCreated(http, x => $"{Prefix}/Project/{id}/Baseline"))
                .WithSummary("FR-PRJ-005 · Lập bản thay đổi kế hoạch (nháp, ghi lý do và ảnh hưởng)");
            projects.MapPatch("/{id:guid}/Baseline/{baselineId:guid}", (Guid id, Guid baselineId, SavePlanRequest b, ISender sender, HttpContext http,
                    CancellationToken ct) => sender.SendVersionedAsync(http, v => new UpdateBaselineCommand(id, baselineId, v, b), ct))
                .WithSummary("Sửa kế hoạch nháp (If-Match)");
            projects.MapPost("/{id:guid}/Baseline/{baselineId:guid}/Cancel", (Guid id, Guid baselineId, ISender sender, HttpContext http,
                    CancellationToken ct) => sender.SendVersionedAsync(http, v => new CancelBaselineChangeCommand(id, baselineId, v), ct))
                .WithSummary("Bỏ bản thay đổi kế hoạch đang soạn (If-Match)");
            projects.MapGet("/{id:guid}/Baseline/Compare", async (Guid id, [FromQuery(Name = "From")] int from, [FromQuery(Name = "To")] int to,
                    ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new CompareBaselinesQuery(id, from, to), ct)).ToOk(http))
                .WithSummary("FR-PRJ-005 · So sánh hai phiên bản kế hoạch (nội dung, mốc, hạn công việc)");
            projects.MapGet("/{id:guid}/Cost", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetProjectCostQuery(id), ct)).ToOk(http))
                .WithSummary("FR-PRJ-006 · Chi phí truy về nguồn: FIN, PUR, INV, nhân công (quyền riêng)");
            projects.MapGet("/{id:guid}/Risk", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetProjectRisksQuery(id), ct)).ToOk(http))
                .WithSummary("WF10 · Rủi ro gắn dự án và hành động khắc phục giao thành công việc của dự án (RSK)");
            projects.MapGet("/{id:guid}/Project_Task", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListProjectTasksQuery(id), ct)).ToOk(http))
                .WithSummary("UI-PRJ-02 · Công việc của dự án");
            projects.MapGet("/{id:guid}/Project_Milestone", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListProjectMilestonesQuery(id), ct)).ToOk(http))
                .WithSummary("UI-PRJ-03 · Mốc và nghiệm thu");

            var tasks = api.MapResource("Project_Task", "PRJ");
            tasks.MapPost("/", async (CreateProjectTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateProjectTaskCommand(b.ProjectId, b.ParentTaskId, b.Name, b.OwnerUserId, b.DueAt), ct))
                    .ToCreated(http, x => $"{Prefix}/Project_Task/{x.Task.Id}"))
                .WithSummary("FR-PRJ-002 · Thêm công việc (cha/con, người phụ trách, hạn)");
            tasks.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetProjectTaskQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết công việc: cập nhật, phụ thuộc, vướng mắc đang mở");
            tasks.MapPatch("/{id:guid}", (Guid id, UpdateProjectTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateProjectTaskCommand(id, v, b.ParentTaskId, b.Name, b.OwnerUserId, b.DueAt, b.Reason), ct))
                .WithSummary("FR-PRJ-002 · Sửa công việc (If-Match); đổi hạn khi dự án đang thực hiện phải ghi lý do");
            tasks.MapPost("/{id:guid}/Complete", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CompleteProjectTaskCommand(id, v), ct))
                .WithSummary("Hoàn thành công việc (If-Match) – không đồng nghĩa nghiệm thu (FR-PRJ-007)");
            tasks.MapPost("/{id:guid}/Reopen", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReopenProjectTaskCommand(id, v), ct))
                .WithSummary("Mở lại công việc đã hoàn thành (If-Match)");
            tasks.MapPost("/{id:guid}/Cancel", (Guid id, ProjectReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelProjectTaskCommand(id, v, b.Reason), ct))
                .WithSummary("Hủy công việc (If-Match, lý do ghi Audit_Log)");
            tasks.MapPost("/{id:guid}/Update", async (Guid id, AddTaskUpdateRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AddTaskUpdateCommand(id, b.Kind, b.Progress, b.Note, b.RelatedUpdateId), ct)).ToOk(http))
                .WithSummary("FR-PRJ-003 · Cập nhật tiến độ, trao đổi, vướng mắc (người phối hợp chỉ trong công việc được giao)");
            tasks.MapPost("/{id:guid}/Dependency", async (Guid id, AddDependencyRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AddTaskDependencyCommand(id, b.PredecessorTaskId), ct)).ToOk(http))
                .WithSummary("NV-08 · Thêm công việc phải xong trước (chặn vòng lặp)");

            var dependencies = api.MapResource("Project_Task_Dependency", "PRJ");
            dependencies.MapPost("/{id:guid}/Remove", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new RemoveTaskDependencyCommand(id, v), ct))
                .WithSummary("Gỡ phụ thuộc (If-Match)");

            var milestones = api.MapResource("Project_Milestone", "PRJ");
            milestones.MapPost("/{id:guid}/Submit", (Guid id, SubmitMilestoneRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAcceptedAsync(http, v => new SubmitMilestoneCommand(id, v, b.DocumentId, b.Conclusion), WorkflowLocation, ct))
                .WithSummary("FR-PRJ-007 · Trình nghiệm thu mốc qua SYS (202, If-Match) kèm tài liệu bằng chứng");

            var timesheets = api.MapResource("Timesheet", "PRJ");
            timesheets.MapGet("/", async ([FromQuery(Name = "Project_ID")] Guid? projectId, [FromQuery(Name = "Employee_ID")] Guid? employeeId,
                    [FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to, [FromQuery(Name = "Status")] TimesheetStatus? status,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListTimesheetsQuery(projectId, employeeId, from, to, status), ct)).ToOk(http))
                .WithSummary("FR-PRJ-004 · Thời gian công việc (của mình, công việc/dự án mình phụ trách, dự án trong phạm vi)");
            timesheets.MapPost("/", async (CreateTimesheetRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateTimesheetCommand(b.ProjectTaskId, b.WorkDate, b.Minutes), ct))
                    .ToCreated(http, x => $"{Prefix}/Timesheet/{x.Id}"))
                .WithSummary("FR-PRJ-004 · Ghi thời gian (nháp) – không cộng vào chấm công/lương (BR-TIME-02)");
            timesheets.MapPatch("/{id:guid}", (Guid id, UpdateTimesheetRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateTimesheetCommand(id, v, b.WorkDate, b.Minutes), ct))
                .WithSummary("Sửa timesheet nháp (If-Match)");
            timesheets.MapPost("/{id:guid}/Submit", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SubmitTimesheetCommand(id, v), ct))
                .WithSummary("Trình timesheet (If-Match)");
            timesheets.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelTimesheetCommand(id, v), ct))
                .WithSummary("Hủy timesheet nháp (If-Match)");
            timesheets.MapPost("/{id:guid}/Approve", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ApproveTimesheetCommand(id, v), ct))
                .WithSummary("Duyệt timesheet – người phụ trách công việc hoặc chủ dự án (If-Match)");
            timesheets.MapPost("/{id:guid}/Return", (Guid id, ReturnTimesheetRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReturnTimesheetCommand(id, v, b.Reason), ct))
                .WithSummary("Trả lại timesheet kèm lý do (If-Match)");

            var rates = api.MapResource("Project_Labor_Rate", "PRJ");
            rates.MapGet("/", async ([FromQuery(Name = "Position_ID")] Guid? positionId, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListLaborRatesQuery(positionId), ct)).ToOk(http))
                .WithSummary("FR-PRJ-006 · Đơn giá nhân công theo chức danh (quyền riêng)");
            rates.MapPost("/", async (CreateLaborRateRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateLaborRateCommand(b.PositionId, b.HourlyRate, b.CurrencyCode, b.EffectiveFrom), ct))
                    .ToCreated(http, _ => $"{Prefix}/Project_Labor_Rate"))
                .WithSummary("Thêm đơn giá (không trùng khoảng hiệu lực của cùng chức danh)");
            rates.MapPost("/{id:guid}/End", (Guid id, EndLaborRateRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new EndLaborRateCommand(id, v, b.LastDay), ct))
                .WithSummary("Kết thúc hiệu lực đơn giá (If-Match)");
        }

        private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, WorkflowLocation);

        private static string WorkflowLocation(WorkflowInstanceDto x) => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}";
    }

    internal sealed class ProjectListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public ProjectStatus? Status { get; set; }
    }
}

namespace Ems.Modules.Projects.Infrastructure.Persistence
{
    /// <summary>Schema Project (PRJ): dự án, công việc, mốc, timesheet (+ 4 bảng mở rộng: kế hoạch, phụ thuộc, cập nhật, đơn giá).</summary>
    public sealed class ProjectsDbContext(DbContextOptions<ProjectsDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), IProjectsDbContext
    {
        public const string SchemaName = "Project";

        public override string Schema => SchemaName;

        public DbSet<Project> Projects => Set<Project>();
        public DbSet<ProjectBaseline> ProjectBaselines => Set<ProjectBaseline>();
        public DbSet<ProjectTask> ProjectTasks => Set<ProjectTask>();
        public DbSet<ProjectTaskDependency> ProjectTaskDependencies => Set<ProjectTaskDependency>();
        public DbSet<ProjectTaskUpdate> ProjectTaskUpdates => Set<ProjectTaskUpdate>();
        public DbSet<ProjectMilestone> ProjectMilestones => Set<ProjectMilestone>();
        public DbSet<Timesheet> Timesheets => Set<Timesheet>();
        public DbSet<ProjectLaborRate> ProjectLaborRates => Set<ProjectLaborRate>();

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProjectsDbContext).Assembly);
    }

    public sealed class ProjectsDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<ProjectsDbContext>
    {
        protected override string Schema => ProjectsDbContext.SchemaName;

        protected override ProjectsDbContext Create(DbContextOptions<ProjectsDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class ProjectBaselineConfiguration
    {
        // FR-PRJ-005: số phiên bản kế hoạch duy nhất theo dự án (hai bản thay đổi lập song song → một bên 409).
        partial void ConfigureCustom(EntityTypeBuilder<ProjectBaseline> builder) =>
            builder.HasCompanyUniqueIndex(nameof(ProjectBaseline.ProjectId), nameof(ProjectBaseline.VersionNumber));
    }

    internal sealed partial class TimesheetConfiguration
    {
        // Tổng phút một người một ngày (FR-PRJ-004).
        partial void ConfigureCustom(EntityTypeBuilder<Timesheet> builder) => builder.HasIndex(x => new { x.EmployeeId, x.WorkDate });
    }

    internal sealed partial class ProjectLaborRateConfiguration
    {
        // Tra đơn giá theo chức danh tại ngày làm việc trong công ty (bộ lọc Company_ID) – như mọi bảng khác, index bắt đầu bằng Company_ID.
        partial void ConfigureCustom(EntityTypeBuilder<ProjectLaborRate> builder) =>
            builder.HasIndex(x => new { x.CompanyId, x.PositionId, x.EffectiveFrom });
    }
}
