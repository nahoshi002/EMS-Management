using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Finance.Application;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Application.Payments;
using Ems.Modules.Finance.Application.Requests;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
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

namespace Ems.Modules.Finance.Infrastructure
{
    /// <summary>FIN · Ngân sách, thanh toán, công nợ. Endpoint theo danh mục API-FIN (sổ 06) và các tài nguyên đi kèm.</summary>
    public sealed class FinanceModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "FIN";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.FinanceDbContext>(configuration, Persistence.FinanceDbContext.SchemaName);
            services.AddDataCorrection<Persistence.FinanceDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<IFinanceDbContext>(sp => sp.GetRequiredService<Persistence.FinanceDbContext>());
            services.AddFinanceApplication();
        }

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var budgets = api.MapResource("Budget", "FIN");
            budgets.MapGet("/", async ([AsParameters] BudgetListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListBudgetsQuery(p.ToPageRequest(), p.Code, p.Status, p.Search), ct)).ToOk(http))
                .WithSummary("API-FIN-01 · Danh sách ngân sách (theo phạm vi đơn vị)");
            budgets.MapPost("/", async (CreateBudgetRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateBudgetCommand(b.Code, b.DepartmentId, b.ProjectId, b.StartDate, b.EndDate, b.CurrencyCode, b.Lines), ct))
                    .ToCreated(http, x => $"{Prefix}/Budget/{x.Budget.Id}"))
                .WithSummary("API-FIN-02 · Tạo ngân sách nháp (phiên bản 1) với khoản mục");
            budgets.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetBudgetQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-FIN-03 · Chi tiết: gốc, điều chỉnh, cam kết, đã chi, khả dụng từng khoản mục");
            budgets.MapPatch("/{id:guid}", (Guid id, UpdateBudgetRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateBudgetCommand(id, v, b.DepartmentId, b.StartDate, b.EndDate, b.CurrencyCode, b.Lines), ct))
                .WithSummary("API-FIN-04 · Sửa bản nháp (If-Match); bản điều chỉnh chỉ đổi số điều chỉnh");
            budgets.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitBudgetCommand(id), ct)))
                .WithSummary("API-FIN-05 · Trình duyệt ngân sách/điều chỉnh qua SYS (202)");
            budgets.MapGet("/Report", async ([FromQuery(Name = "Budget_ID")] Guid? budgetId, [FromQuery(Name = "Format")] string? format,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetBudgetReportQuery(budgetId), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    return file switch
                    {
                        null => Results.Ok(result.Value),
                        Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv =>
                            Results.File(BudgetReportCsv.Write(result.Value), "text/csv; charset=utf-8", "ngan-sach-thuc-hien.csv"),
                        _ => ReportFiles.File(http, file.Value, () => BudgetReportCsv.Write(result.Value), () => FinanceReportDocument.Build(result.Value),
                            $"ngan-sach-thuc-hien-{result.Value.AsOf:yyyyMMdd}"),
                    };
                })
                .Produces<BudgetReportDto>()
                .WithSummary("API-FIN-06 · Ngân sách so với thực hiện (FR-FIN-008), truy về chứng từ gốc (Format=csv|xlsx|pdf)");
            budgets.MapPost("/{id:guid}/Revise", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ReviseBudgetCommand(id), ct)).ToCreated(http, x => $"{Prefix}/Budget/{x.Budget.Id}"))
                .WithSummary("FR-FIN-001 · Lập phiên bản điều chỉnh (nháp) từ ngân sách đang dùng");
            budgets.MapPost("/{id:guid}/Close", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CloseBudgetCommand(id, v), ct))
                .WithSummary("Đóng ngân sách không còn cam kết mở (If-Match)");

            var requests = api.MapResource("Finance_Request", "FIN");
            requests.MapGet("/", async ([AsParameters] RequestListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListFinanceRequestsQuery(p.ToPageRequest(), p.Type, p.Status, p.EmployeeId, p.PartnerId, p.Search, p.Unpaid == true), ct)).ToOk(http))
                .WithSummary("Đề nghị thu chi, tạm ứng trong phạm vi");
            requests.MapPost("/", async (CreateFinanceRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateFinanceRequestCommand(b.Type, b.EmployeeId, b.PartnerId, b.Amount, b.CurrencyCode, b.DueDate,
                        b.BudgetLineId, b.DuplicateOverrideReason), ct)).ToCreated(http, x => $"{Prefix}/Finance_Request/{x.Request.Id}"))
                .WithSummary("API-FIN-07 · Lập đề nghị chi/thu/tạm ứng/quyết toán (409 vượt ngân sách hoặc nghi trùng)");
            requests.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetFinanceRequestQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết đề nghị: đã thanh toán, còn lại, cam kết ngân sách, công nợ");
            requests.MapPatch("/{id:guid}", (Guid id, UpdateFinanceRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateFinanceRequestCommand(id, v, b.EmployeeId, b.PartnerId, b.Amount, b.CurrencyCode,
                        b.DueDate), ct))
                .WithSummary("Sửa đề nghị nháp (If-Match) – kiểm tra lại ngân sách giữ");
            requests.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitFinanceRequestCommand(id), ct)))
                .WithSummary("Trình duyệt đề nghị qua SYS (202) – duyệt chưa phải đã chuyển tiền");
            requests.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelFinanceRequestCommand(id, v), ct))
                .WithSummary("Hủy đề nghị chưa chi (If-Match): giải phóng cam kết ngân sách");
            requests.MapGet("/Advance_Balance", async ([FromQuery(Name = "Employee_ID")] Guid employeeId, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new GetAdvanceBalanceQuery(employeeId), ct)).ToOk(http))
                .WithSummary("FR-FIN-004 · Số còn phải thu/phải trả của nhân viên sau tạm ứng và hoàn ứng");

            var payments = api.MapResource("Payment", "FIN");
            payments.MapGet("/", async ([AsParameters] PaymentListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListPaymentsQuery(p.ToPageRequest(), p.FinanceRequestId, p.Status, p.Search), ct)).ToOk(http))
                .WithSummary("Thanh toán thực tế");
            payments.MapPost("/", async (RecordPaymentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RecordPaymentCommand(b.FinanceRequestId, b.Reference, b.Amount, b.CurrencyCode, b.OccurredAt,
                        b.DuplicateOverrideReason), ct)).ToCreated(http, x => $"{Prefix}/Payment/{x.Payment.Id}"))
                .WithSummary("API-FIN-08 · Ghi thanh toán thực tế theo đề nghị đã duyệt (409 vượt số tiền hoặc nghi trùng)");
            payments.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetPaymentQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết thanh toán và phân bổ công nợ");
            payments.MapPost("/{id:guid}/Reconcile", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ReconcilePaymentCommand(id, v), ct))
                .WithSummary("Đối soát với sao kê (If-Match)");
            payments.MapPost("/{id:guid}/Cancel", (Guid id, CancelPaymentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelPaymentCommand(id, v, b.Reason), ct))
                .WithSummary("Hủy thanh toán chưa đối soát (If-Match, lý do) – ghi phân bổ ngược");
            payments.MapPost("/Accounting_Export", async (ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    var result = await sender.Send(new ExportAccountingCommand(), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    http.Response.Headers["X-Exported-Count"] = result.Value.Exported.ToString();
                    http.Response.Headers["X-Skipped-Count"] = result.Value.Skipped.ToString();
                    return Results.File(result.Value.Content, "text/csv; charset=utf-8", "chung-tu-ke-toan.csv");
                })
                .WithSummary("FR-FIN-007 · Xuất thanh toán đã đối soát cho kế toán (mã tham chiếu duy nhất; xuất lại không tạo dòng thứ hai)");

            var debts = api.MapResource("Debt", "FIN");
            debts.MapGet("/", async ([AsParameters] DebtListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListDebtsQuery(p.ToPageRequest(), p.PartnerId, p.Type, p.Status, p.Search, p.Overdue == true), ct)).ToOk(http))
                .WithSummary("API-FIN-09 · Công nợ phải thu/phải trả và số dư");
            debts.MapGet("/{id:guid}/Settlements", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListDebtSettlementsQuery(id), ct)).ToOk(http))
                .WithSummary("FR-FIN-005 · Từng lần thanh toán phân bổ vào công nợ");
            debts.MapGet("/Aging", async ([FromQuery(Name = "As_Of")] DateOnly? asOf, [FromQuery(Name = "Format")] string? format, ISender sender,
                    HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetDebtAgingQuery(asOf), ct);
                    if (file is null || result.IsFailure) return result.ToOk(http);
                    var document = FinanceReportDocument.Build(result.Value);
                    return ReportFiles.File(http, file.Value, () => FinanceReportDocument.FirstSectionCsv(document), () => document,
                        $"tuoi-no-{result.Value.AsOf:yyyyMMdd}");
                })
                .Produces<DebtAgingDto>()
                .WithSummary("FR-FIN-008 · Tuổi nợ theo loại và tiền tệ (Format=csv|xlsx|pdf)");

            api.MapResource("Finance_Report", "FIN").MapGet("/Cash_Flow", async ([FromQuery(Name = "From")] DateOnly from,
                    [FromQuery(Name = "To")] DateOnly to, [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetCashFlowQuery(from, to), ct);
                    if (file is null || result.IsFailure) return result.ToOk(http);
                    var document = FinanceReportDocument.Build(result.Value);
                    return ReportFiles.File(http, file.Value, () => FinanceReportDocument.FirstSectionCsv(document), () => document,
                        $"dong-tien-{result.Value.From:yyyyMMdd}-{result.Value.To:yyyyMMdd}");
                })
                .Produces<CashFlowDto>()
                .WithSummary("FR-FIN-008 · Dòng tiền thực tế theo tháng và dự kiến theo tiền tệ (Format=csv|xlsx|pdf)");
        }

        private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
    }

    internal sealed class BudgetListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Code")] public string? Code { get; set; }
        [FromQuery(Name = "Status")] public BudgetStatus? Status { get; set; }
    }

    internal sealed class RequestListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Type")] public FinanceRequestType? Type { get; set; }
        [FromQuery(Name = "Status")] public FinanceRequestStatus? Status { get; set; }
        [FromQuery(Name = "Employee_ID")] public Guid? EmployeeId { get; set; }
        [FromQuery(Name = "Partner_ID")] public Guid? PartnerId { get; set; }
        [FromQuery(Name = "Unpaid")] public bool? Unpaid { get; set; }
    }

    internal sealed class PaymentListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Finance_Request_ID")] public Guid? FinanceRequestId { get; set; }
        [FromQuery(Name = "Status")] public PaymentStatus? Status { get; set; }
    }

    internal sealed class DebtListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Partner_ID")] public Guid? PartnerId { get; set; }
        [FromQuery(Name = "Type")] public DebtType? Type { get; set; }
        [FromQuery(Name = "Status")] public DebtStatus? Status { get; set; }
        [FromQuery(Name = "Overdue")] public bool? Overdue { get; set; }
    }
}

namespace Ems.Modules.Finance.Infrastructure.Persistence
{
    /// <summary>Schema Finance (FIN): ngân sách, khoản mục, cam kết, đề nghị, thanh toán, công nợ, phân bổ.</summary>
    public sealed class FinanceDbContext(DbContextOptions<FinanceDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), IFinanceDbContext
    {
        public const string SchemaName = "Finance";

        public override string Schema => SchemaName;

        public DbSet<Budget> Budgets => Set<Budget>();
        public DbSet<BudgetLine> BudgetLines => Set<BudgetLine>();
        public DbSet<BudgetReservation> BudgetReservations => Set<BudgetReservation>();
        public DbSet<FinanceRequest> FinanceRequests => Set<FinanceRequest>();
        public DbSet<Payment> Payments => Set<Payment>();
        public DbSet<Debt> Debts => Set<Debt>();
        public DbSet<DebtSettlement> DebtSettlements => Set<DebtSettlement>();

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(FinanceDbContext).Assembly);
    }

    public sealed class FinanceDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<FinanceDbContext>
    {
        protected override string Schema => FinanceDbContext.SchemaName;

        protected override FinanceDbContext Create(DbContextOptions<FinanceDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class BudgetLineConfiguration
    {
        // Một dòng mỗi khoản mục trong một phiên bản ngân sách.
        partial void ConfigureCustom(EntityTypeBuilder<BudgetLine> builder) =>
            builder.HasIndex(x => new { x.CompanyId, x.BudgetId, x.CategoryCode }).IsUnique();
    }

    internal sealed partial class BudgetReservationConfiguration
    {
        // Một cam kết mỗi (chứng từ nguồn, khoản mục) – đơn mua giữ nhiều khoản mục (liên kết đa loại – không FK, quy tắc 11).
        partial void ConfigureCustom(EntityTypeBuilder<BudgetReservation> builder) =>
            builder.HasIndex(x => new { x.CompanyId, x.SourceType, x.SourceId, x.BudgetLineId }).IsUnique();
    }

    internal sealed partial class DebtConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<Debt> builder) => builder.HasIndex(x => new { x.CompanyId, x.SourceType, x.SourceId });
    }

    internal sealed partial class PaymentConfiguration
    {
        // FR-FIN-006 tra trùng theo mã giao dịch.
        partial void ConfigureCustom(EntityTypeBuilder<Payment> builder) => builder.HasIndex(x => new { x.CompanyId, x.Reference });
    }
}
