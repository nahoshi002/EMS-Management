using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Training.Application;
using Ems.Modules.Training.Application.Commitments;
using Ems.Modules.Training.Application.Courses;
using Ems.Modules.Training.Contracts;
using Ems.Modules.Training.Domain;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Training.Infrastructure
{
    /// <summary>TRN · Đào tạo (schema Training). Endpoint theo API-TRN-01..07 (sổ 06) và UI-TRN-01..03.</summary>
    public sealed class TrainingModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "TRN";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.TrainingDbContext>(configuration, Persistence.TrainingDbContext.SchemaName);
            services.AddDataCorrection<Persistence.TrainingDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<ITrainingDbContext>(sp => sp.GetRequiredService<Persistence.TrainingDbContext>());
            services.AddTrainingApplication();
            services.AddOptions<TrainingOptions>().Bind(configuration.GetSection(TrainingOptions.SectionName));
            services.AddOptions<CommitmentLifecycleOptions>().Bind(configuration.GetSection(CommitmentLifecycleOptions.SectionName));
            // FR-TRN-006: chỉ Worker chạy tác vụ định kỳ; API chỉ đăng ký.
            services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, CommitmentLifecycleJob>();
        }

        private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, WorkflowLocation);

        private static string WorkflowLocation(WorkflowInstanceDto x) => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}";

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var needs = api.MapResource("Training_Need", "TRN");
            needs.MapGet("/", async ([FromQuery(Name = "Status")] TrainingNeedStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListTrainingNeedsQuery(status), ct)).ToOk(http))
                .WithSummary("UI-TRN-01 · Nhu cầu đào tạo");
            needs.MapPost("/", async (CreateTrainingNeedRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateTrainingNeedCommand(b.EmployeeId, b.PositionId, b.CredentialTypeId, b.Objective, b.Reason), ct))
                    .ToCreated(http, x => $"{Prefix}/Training_Need/{x.Id}"))
                .WithSummary("FR-TRN-001 · Đề nghị đào tạo: mục tiêu, đối tượng, lý do");
            needs.MapPost("/{id:guid}/Plan", (Guid id, PlanTrainingNeedRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new PlanTrainingNeedCommand(id, v, b.TrainingCourseId), ct))
                .WithSummary("Gắn khóa học đáp ứng đề nghị (If-Match)");
            needs.MapPost("/{id:guid}/Close", (Guid id, TrainingReasonRequest b, [FromQuery(Name = "Rejected")] bool? rejected, ISender sender, HttpContext http,
                    CancellationToken ct) => sender.SendVersionedAsync(http, v => new CloseTrainingNeedCommand(id, v, rejected == true, b.Reason), ct))
                .WithSummary("Đóng/từ chối đề nghị có lý do (If-Match)");

            var courses = api.MapResource("Training_Course", "TRN");
            courses.MapGet("/", async ([FromQuery(Name = "Status")] TrainingCourseStatus? status,
                    [FromQuery(Name = "Starting_Within_Days")] int? startingWithinDays, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListTrainingCoursesQuery(status, startingWithinDays), ct)).ToOk(http))
                .WithSummary("API-TRN-01 · Khóa học");
            courses.MapPost("/", async (SaveTrainingCourseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateTrainingCourseCommand(b.Code, b.Name, b.StartAt, b.EndAt, b.BudgetAmount, b.CurrencyCode, b.Instructor, b.Location,
                        b.CredentialTypeId), ct)).ToCreated(http, x => $"{Prefix}/Training_Course/{x.Course.Id}"))
                .WithSummary("API-TRN-02 · Kế hoạch khóa học (nháp): lịch, dự toán, giảng viên, chứng chỉ cấp");
            courses.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                    [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetTrainingReportQuery(from, to), ct);
                    if (file is not { } f || result.IsFailure) return (IResult)result.ToOk(http);
                    var document = TrainingReportDocument.Build(result.Value);
                    return ReportFiles.File(http, f, () => TrainingReportDocument.Csv(document), () => document,
                        $"bao-cao-dao-tao-{result.Value.From:yyyyMMdd}-{result.Value.To:yyyyMMdd}");
                })
                .Produces<TrainingReportDto>()
                .WithSummary("API-TRN-06 · Khóa học, tham gia/hoàn thành/đạt/chứng chỉ, dự toán và thực chi theo tiền tệ (Format=json|csv|xlsx|pdf)");
            courses.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetTrainingCourseQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-TRN-03 · Chi tiết, danh sách học viên, đề nghị liên quan");
            courses.MapPatch("/{id:guid}", (Guid id, UpdateTrainingCourseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateTrainingCourseCommand(id, v, b.Name, b.StartAt, b.EndAt, b.BudgetAmount, b.CurrencyCode,
                        b.Instructor, b.Location, b.CredentialTypeId), ct))
                .WithSummary("API-TRN-04 · Cập nhật (If-Match); tăng dự toán quá ngưỡng → duyệt lại");
            courses.MapPost("/{id:guid}/Submit", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAcceptedAsync(http, v => new SubmitTrainingCourseCommand(id, v), WorkflowLocation, ct))
                .WithSummary("API-TRN-05 · Trình khóa học + danh sách cử đi học qua SYS (202, If-Match)");
            courses.MapPost("/{id:guid}/Start", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new StartTrainingCourseCommand(id, v), ct));
            courses.MapPost("/{id:guid}/Complete", (Guid id, CompleteTrainingCourseRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CompleteTrainingCourseCommand(id, v, b.ActualCost), ct))
                .WithSummary("FR-TRN-006 · Kết thúc kèm chi phí thực tế (If-Match)");
            courses.MapPost("/{id:guid}/Cancel", (Guid id, TrainingReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelTrainingCourseCommand(id, v, b.Reason), ct));

            var enrollments = api.MapResource("Training_Enrollment", "TRN");
            enrollments.MapPost("/", async (EnrollRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new EnrollCommand(b.TrainingCourseId, b.EmployeeId), ct)).ToCreated(http, x => $"{Prefix}/Training_Enrollment/{x.Enrollment.Id}"))
                .WithSummary("API-TRN-07 · Ghi danh (trùng cùng lớp → 409; trùng giờ lớp khác → cảnh báo)");
            enrollments.MapPost("/{id:guid}/Submit", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAcceptedAsync(http, v => new SubmitEnrollmentCommand(id, v), WorkflowLocation, ct))
                .WithSummary("Trình duyệt cử đi học cho học viên thêm sau khi khóa học đã duyệt (202, If-Match)");
            enrollments.MapPost("/{id:guid}/Withdraw", (Guid id, TrainingReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new WithdrawEnrollmentCommand(id, v, b.Reason), ct))
                .WithSummary("Rút tên có lý do (không xóa, If-Match)");
            enrollments.MapPost("/{id:guid}/Result", (Guid id, RecordResultRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new RecordEnrollmentResultCommand(id, v, b.Attendance, b.Completion, b.Assessment, b.AssessmentNote), ct))
                .WithSummary("FR-TRN-004 · Tham gia, hoàn thành, đánh giá (If-Match)");
            enrollments.MapPost("/{id:guid}/Credential", (Guid id, RecordCredentialRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new RecordEnrollmentCredentialCommand(id, v, b.Number, b.Issuer, b.ValidFrom, b.ValidTo, b.NoExpiry,
                        b.DocumentId), ct))
                .WithSummary("FR-TRN-005 · Ghi nhận chứng chỉ cho học viên đạt – hồ sơ CER chờ xác minh (If-Match)");

            var commitments = api.MapResource("Training_Commitment", "TRN");
            commitments.MapGet("/", async ([FromQuery(Name = "Status")] TrainingCommitmentStatus? status, [FromQuery(Name = "Training_Course_ID")] Guid? courseId,
                    [FromQuery(Name = "Employee_ID")] Guid? employeeId, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListTrainingCommitmentsQuery(status, courseId, employeeId), ct)).ToOk(http))
                .WithSummary("FR-TRN-006 · Cam kết đào tạo kèm nhân viên, khóa học, khoản hoàn trả");
            commitments.MapGet("/Suggestion", async ([FromQuery(Name = "Training_Enrollment_ID")] Guid enrollmentId, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new GetTrainingCommitmentSuggestionQuery(enrollmentId), ct)).ToOk(http))
                .WithSummary("Gợi ý số tiền (chi phí thực tế ÷ số học viên tham gia) và ngày bắt đầu – không tự áp");
            commitments.MapPost("/", async (CreateTrainingCommitmentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateTrainingCommitmentCommand(b.TrainingEnrollmentId, b.ServiceMonths, b.Amount, b.CurrencyCode, b.StartDate,
                        b.SignedDocumentId), ct)).ToCreated(http, x => $"{Prefix}/Training_Commitment/{x.Commitment.Id}"))
                .WithSummary("FR-TRN-006 · Lập cam kết (nháp) cho ghi danh đã duyệt");
            commitments.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetTrainingCommitmentQuery(id), ct)).ToOkWithETag(http));
            commitments.MapPatch("/{id:guid}", (Guid id, UpdateTrainingCommitmentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateTrainingCommitmentCommand(id, v, b.ServiceMonths, b.Amount, b.CurrencyCode, b.StartDate,
                        b.SignedDocumentId), ct))
                .WithSummary("Sửa cam kết nháp (If-Match)");
            commitments.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ActivateTrainingCommitmentCommand(id, v), ct))
                .WithSummary("Hiệu lực cam kết – cần văn bản đã ký (If-Match)");
            commitments.MapPost("/{id:guid}/Waive", (Guid id, TrainingReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new WaiveTrainingCommitmentCommand(id, v, b.Reason), ct))
                .WithSummary("Miễn cam kết có lý do (If-Match)");

            var repayments = api.MapResource("Training_Repayment", "TRN");
            repayments.MapPatch("/{id:guid}", (Guid id, AdjustTrainingRepaymentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new AdjustTrainingRepaymentCommand(id, v, b.Amount, b.Note), ct))
                .WithSummary("Điều chỉnh khoản hoàn trả nháp; khác số tính → bắt buộc lý do (If-Match)");
            repayments.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitTrainingRepaymentCommand(id), ct)))
                .WithSummary("Trình duyệt khoản hoàn trả qua SYS (202)");
            repayments.MapPost("/{id:guid}/Cancel", (Guid id, TrainingReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelTrainingRepaymentCommand(id, v, b.Reason), ct))
                .WithSummary("Miễn hoàn trả (hủy khoản nháp) có lý do → cam kết được miễn (If-Match)");
            repayments.MapPost("/{id:guid}/Collect", (Guid id, CollectTrainingRepaymentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CollectTrainingRepaymentCommand(id, v, b.CollectedOn, b.EvidenceDocumentId), ct))
                .WithSummary("Ghi nhận đã thu: ngày thu + chứng từ DOC (If-Match)");
        }
    }
}

namespace Ems.Modules.Training.Infrastructure.Persistence
{
    /// <summary>Schema Training (TRN): khóa học, ghi danh (+ 5 bảng mở rộng).</summary>
    public sealed class TrainingDbContext(DbContextOptions<TrainingDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), ITrainingDbContext
    {
        public const string SchemaName = "Training";

        public override string Schema => SchemaName;

        public DbSet<TrainingCourse> TrainingCourses => Set<TrainingCourse>();
        public DbSet<TrainingCourseDetail> TrainingCourseDetails => Set<TrainingCourseDetail>();
        public DbSet<TrainingEnrollment> TrainingEnrollments => Set<TrainingEnrollment>();
        public DbSet<TrainingEnrollmentState> TrainingEnrollmentStates => Set<TrainingEnrollmentState>();
        public DbSet<TrainingNeed> TrainingNeeds => Set<TrainingNeed>();
        public DbSet<TrainingCommitment> TrainingCommitments => Set<TrainingCommitment>();
        public DbSet<TrainingRepayment> TrainingRepayments => Set<TrainingRepayment>();

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(TrainingDbContext).Assembly);
    }

    public sealed class TrainingDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<TrainingDbContext>
    {
        protected override string Schema => TrainingDbContext.SchemaName;

        protected override TrainingDbContext Create(DbContextOptions<TrainingDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class TrainingCourseDetailConfiguration
    {
        // Bảng chi tiết 1–1 với khóa học.
        partial void ConfigureCustom(EntityTypeBuilder<TrainingCourseDetail> builder) =>
            builder.HasCompanyUniqueIndex(nameof(TrainingCourseDetail.TrainingCourseId));
    }

    internal sealed partial class TrainingEnrollmentStateConfiguration
    {
        // Trạng thái 1–1 với ghi danh.
        partial void ConfigureCustom(EntityTypeBuilder<TrainingEnrollmentState> builder) =>
            builder.HasCompanyUniqueIndex(nameof(TrainingEnrollmentState.TrainingEnrollmentId));
    }

    internal sealed partial class TrainingEnrollmentConfiguration
    {
        // FR-TRN-003: tra ghi danh theo người (chặn trùng cùng lớp, cảnh báo trùng lịch).
        partial void ConfigureCustom(EntityTypeBuilder<TrainingEnrollment> builder) => builder.HasIndex(x => new { x.EmployeeId, x.TrainingCourseId });
    }

    internal sealed partial class TrainingCommitmentConfiguration
    {
        // FR-TRN-006: một cam kết cho mỗi ghi danh.
        partial void ConfigureCustom(EntityTypeBuilder<TrainingCommitment> builder) =>
            builder.HasCompanyUniqueIndex(nameof(TrainingCommitment.TrainingEnrollmentId));
    }

    internal sealed partial class TrainingRepaymentConfiguration
    {
        // FR-TRN-006: tối đa một khoản hoàn trả cho mỗi cam kết (Worker chạy lặp/song song không tạo trùng).
        partial void ConfigureCustom(EntityTypeBuilder<TrainingRepayment> builder) =>
            builder.HasCompanyUniqueIndex(nameof(TrainingRepayment.TrainingCommitmentId));
    }
}
