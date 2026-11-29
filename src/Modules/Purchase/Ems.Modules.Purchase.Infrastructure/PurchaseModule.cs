using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Purchase.Application;
using Ems.Modules.Purchase.Application.Invoices;
using Ems.Modules.Purchase.Application.Orders;
using Ems.Modules.Purchase.Application.Requests;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Purchase.Domain;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Purchase.Infrastructure
{
    /// <summary>PUR · Mua sắm. Endpoint theo danh mục API-PUR (sổ 06) và các tài nguyên đi kèm.</summary>
    public sealed class PurchaseModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "PUR";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.PurchaseDbContext>(configuration, Persistence.PurchaseDbContext.SchemaName);
            services.AddDataCorrection<Persistence.PurchaseDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<IPurchaseDbContext>(sp => sp.GetRequiredService<Persistence.PurchaseDbContext>());
            services.AddPurchaseApplication();
            services.AddOptions<PurchaseOptions>().Bind(configuration.GetSection(PurchaseOptions.SectionName));
        }

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var partners = api.MapResource("Partner", "PUR");
            partners.MapGet("/", async ([AsParameters] PartnerListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListPartnersQuery(p.ToPageRequest(), p.Search, p.Status), ct)).ToOk(http))
                .WithSummary("Danh mục đối tác (tìm theo mã, tên, mã số thuế)");
            partners.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetPartnerQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết đối tác");
            partners.MapPost("/", async (SavePartnerRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreatePartnerCommand(b.Code, b.Name, b.Type, b.TaxNumber, b.Email), ct))
                    .ToCreated(http, x => $"{Prefix}/Partner/{x.Id}"))
                .WithSummary("Tạo đối tác (mã duy nhất trong công ty)");
            partners.MapPatch("/{id:guid}", (Guid id, SavePartnerRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdatePartnerCommand(id, v, b.Code, b.Name, b.Type, b.TaxNumber, b.Email), ct))
                .WithSummary("Sửa đối tác (If-Match); mã không đổi");
            partners.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetPartnerActiveCommand(id, v, false), ct))
                .WithSummary("Ngừng giao dịch (If-Match) – không xóa");
            partners.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetPartnerActiveCommand(id, v, true), ct))
                .WithSummary("Cho giao dịch lại (If-Match)");

            var suppliers = api.MapResource("Supplier", "PUR");
            suppliers.MapGet("/", async ([FromQuery(Name = "Status")] SupplierStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListSuppliersQuery(status), ct)).ToOk(http))
                .WithSummary("UI-PUR-03 · Nhà cung cấp");
            suppliers.MapPost("/", async (CreateSupplierRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateSupplierCommand(b.PartnerId), ct)).ToCreated(http, x => $"{Prefix}/Supplier/{x.Supplier.Id}"))
                .WithSummary("Gán vai trò nhà cung cấp cho đối tác");
            suppliers.MapPost("/{id:guid}/Evaluate", (Guid id, EvaluateSupplierRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new EvaluateSupplierCommand(id, v, b.Rating, b.Period, b.EvidenceDocumentId), ct))
                .WithSummary("FR-PUR-007 · Đánh giá: kết luận, kỳ, bằng chứng; người đánh giá ghi Audit_Log (If-Match)");
            suppliers.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetSupplierActiveCommand(id, v, false), ct))
                .WithSummary("Ngừng chọn nhà cung cấp cho báo giá/đơn mua mới (If-Match)");
            suppliers.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetSupplierActiveCommand(id, v, true), ct))
                .WithSummary("Cho chọn lại (If-Match)");

            var requests = api.MapResource("Purchase_Request", "PUR");
            requests.MapGet("/", async ([AsParameters] RequestListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListPurchaseRequestsQuery(p.ToPageRequest(), p.Status, p.DepartmentId, p.Search, p.AwaitingOrder == true), ct)).ToOk(http))
                .WithSummary("UI-PUR-01 · Nhu cầu mua trong phạm vi đơn vị");
            requests.MapPost("/", async (CreatePurchaseRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreatePurchaseRequestCommand(b.DepartmentId, b.ProjectId, b.Number, b.Reason, b.Lines), ct))
                    .ToCreated(http, x => $"{Prefix}/Purchase_Request/{x.Request.Id}"))
                .WithSummary("API-PUR-07 · Tạo nhu cầu mua (dòng có dự toán và nguồn ngân sách)");
            requests.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetPurchaseRequestQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết nhu cầu: dòng, báo giá, số báo giá tối thiểu theo chính sách");
            requests.MapPatch("/{id:guid}", (Guid id, UpdatePurchaseRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdatePurchaseRequestCommand(id, v, b.DepartmentId, b.Reason, b.Lines), ct))
                .WithSummary("Sửa nhu cầu nháp (If-Match)");
            requests.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitPurchaseRequestCommand(id), ct)))
                .WithSummary("FR-PUR-002 · Kiểm tra ngân sách và trình duyệt qua SYS (202)");
            requests.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelPurchaseRequestCommand(id, v), ct))
                .WithSummary("Hủy nhu cầu chưa có đơn mua (If-Match)");
            requests.MapPost("/{id:guid}/Close", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ClosePurchaseRequestCommand(id, v), ct))
                .WithSummary("Đóng nhu cầu đã duyệt (If-Match)");

            var quotations = api.MapResource("Supplier_Quotation", "PUR");
            quotations.MapPost("/", async (CreateQuotationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateQuotationCommand(b.PurchaseRequestId, b.SupplierId, b.Amount, b.CurrencyCode, b.ValidTo, b.DocumentId), ct))
                    .ToCreated(http, x => $"{Prefix}/Purchase_Request/{x.PurchaseRequestId}"))
                .WithSummary("FR-PUR-003 · Ghi báo giá cho nhu cầu đã duyệt");
            quotations.MapPost("/{id:guid}/Select", async (Guid id, SelectQuotationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new SelectQuotationCommand(id, b.Reason), ct)).ToOk(http))
                .WithSummary("FR-PUR-003 · Chọn báo giá (đủ số báo giá theo chính sách; căn cứ ghi Audit_Log)");

            var orders = api.MapResource("Purchase_Order", "PUR");
            orders.MapGet("/", async ([AsParameters] OrderListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListPurchaseOrdersQuery(p.ToPageRequest(), p.Status, p.Number, p.Search, p.AwaitingReceipt == true), ct)).ToOk(http))
                .WithSummary("API-PUR-01 · Danh sách đơn mua (mọi phiên bản)");
            orders.MapPost("/", async (CreatePurchaseOrderRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreatePurchaseOrderCommand(b.Number, b.SupplierId, b.PurchaseRequestId, b.CurrencyCode, b.ContractDocumentId,
                        b.Lines), ct)).ToCreated(http, x => $"{Prefix}/Purchase_Order/{x.Order.Id}"))
                .WithSummary("API-PUR-02 · Tạo đơn mua nháp theo nhu cầu đã duyệt và báo giá đã chọn");
            orders.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetPurchaseOrderQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-PUR-03 · Chi tiết: dòng, đã nhận/nghiệm thu, đã lập hóa đơn");
            orders.MapPatch("/{id:guid}", (Guid id, UpdatePurchaseOrderRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdatePurchaseOrderCommand(id, v, b.ContractDocumentId, b.Lines), ct))
                .WithSummary("API-PUR-04 · Sửa đơn mua nháp (If-Match)");
            orders.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitPurchaseOrderCommand(id), ct)))
                .WithSummary("API-PUR-05 · Giữ ngân sách (409 nếu vượt) và trình duyệt qua SYS (202)");
            orders.MapGet("/Report", async ([FromQuery(Name = "Purchase_Request_ID")] Guid? requestId, [FromQuery(Name = "Purchase_Order_ID")] Guid? orderId,
                    [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetPurchaseReportQuery(requestId, orderId), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    return file switch
                    {
                        null => Results.Ok(result.Value),
                        Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv =>
                            Results.File(PurchaseReportCsv.Write(result.Value), "text/csv; charset=utf-8", "mua-sam.csv"),
                        _ => ReportFiles.File(http, file.Value, () => PurchaseReportCsv.Write(result.Value), () => PurchaseReportDocument.Build(result.Value),
                            $"mua-sam-{result.Value.AsOf:yyyyMMdd}"),
                    };
                })
                .WithSummary("API-PUR-06 · Tiến độ, cam kết, giá mua; truy từ nhu cầu tới thanh toán (Format=csv|xlsx|pdf)");
            orders.MapPost("/{id:guid}/Revise", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RevisePurchaseOrderCommand(id), ct)).ToCreated(http, x => $"{Prefix}/Purchase_Order/{x.Order.Id}"))
                .WithSummary("FR-PUR-004 · Lập phiên bản mới (nháp) của đơn mua đã duyệt");
            orders.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelPurchaseOrderCommand(id, v), ct))
                .WithSummary("Hủy đơn mua chưa nhận/hóa đơn (If-Match) – cam kết ngân sách về phiên bản hiệu lực");
            orders.MapPost("/{id:guid}/Close", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new ClosePurchaseOrderCommand(id, v), ct))
                .WithSummary("Đóng đơn mua (If-Match) – giải phóng cam kết còn lại");
            orders.MapGet("/{id:guid}/Goods_Receipts", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListGoodsReceiptsQuery(id), ct)).ToOk(http))
                .WithSummary("Phiếu nhận hàng của đơn mua");
            orders.MapGet("/{id:guid}/Service_Acceptances", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListServiceAcceptancesQuery(id), ct)).ToOk(http))
                .WithSummary("Nghiệm thu dịch vụ của đơn mua");
            orders.MapGet("/{id:guid}/Supplier_Invoices", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListSupplierInvoicesQuery(id), ct)).ToOk(http))
                .WithSummary("Hóa đơn của đơn mua");

            var receipts = api.MapResource("Goods_Receipt", "PUR");
            receipts.MapPost("/", async (PostGoodsReceiptRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new PostGoodsReceiptCommand(b.PurchaseOrderId, b.ReceivedAt, b.Lines, b.WarehouseId), ct))
                    .ToCreated(http, x => $"{Prefix}/Purchase_Order/{x.Receipt.PurchaseOrderId}/Goods_Receipts"))
                .WithSummary("API-PUR-08 · Nhận hàng theo dòng đơn mua (409 vượt số lượng còn lại); dòng có vật tư tự nhập kho INV (Warehouse_ID)");
            receipts.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelGoodsReceiptCommand(id, v), ct))
                .WithSummary("Hủy phiếu nhận chưa lập hóa đơn (If-Match)");

            var acceptances = api.MapResource("Service_Acceptance", "PUR");
            acceptances.MapPost("/", async (AcceptServiceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new AcceptServiceCommand(b.PurchaseOrderLineId, b.AcceptedAmount, b.DocumentId), ct))
                    .ToCreated(http, x => $"{Prefix}/Service_Acceptance/{x.Id}"))
                .WithSummary("FR-PUR-005 · Nghiệm thu dịch vụ theo kết quả, kèm tài liệu");
            acceptances.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelServiceAcceptanceCommand(id, v), ct))
                .WithSummary("Hủy nghiệm thu chưa lập hóa đơn (If-Match)");

            var invoices = api.MapResource("Supplier_Invoice", "PUR");
            invoices.MapPost("/", async (CreateSupplierInvoiceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateSupplierInvoiceCommand(b.PurchaseOrderId, b.Number, b.IssuedDate, b.Amount, b.CurrencyCode), ct))
                    .ToCreated(http, x => $"{Prefix}/Supplier_Invoice/{x.Invoice.Id}"))
                .WithSummary("Ghi hóa đơn nhà cung cấp theo đơn mua (báo trùng số hóa đơn)");
            invoices.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetSupplierInvoiceQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết hóa đơn: số liệu đối chiếu, đề nghị chi FIN và tình trạng chi");
            invoices.MapPost("/{id:guid}/Match", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new MatchSupplierInvoiceCommand(id), ct)).ToOk(http))
                .WithSummary("FR-PUR-006 · Đối chiếu 3 chiều: đạt → đề nghị chi nháp ở FIN; ngoài dung sai → On_Hold");
            invoices.MapPost("/{id:guid}/Submit", async (Guid id, SubmitInvoiceExceptionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitInvoiceExceptionCommand(id, b.Reason), ct)))
                .WithSummary("Trình ngoại lệ cho hóa đơn bị giữ (lý do) qua SYS (202)");
            invoices.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelSupplierInvoiceCommand(id, v), ct))
                .WithSummary("Hủy hóa đơn chưa chuyển tài chính (If-Match)");
        }

        private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
    }

    internal sealed class PartnerListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public PartnerStatus? Status { get; set; }
    }

    internal sealed class RequestListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public PurchaseRequestStatus? Status { get; set; }
        [FromQuery(Name = "Department_ID")] public Guid? DepartmentId { get; set; }
        [FromQuery(Name = "Awaiting_Order")] public bool? AwaitingOrder { get; set; }
    }

    internal sealed class OrderListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public PurchaseOrderStatus? Status { get; set; }
        [FromQuery(Name = "Number")] public string? Number { get; set; }
        [FromQuery(Name = "Awaiting_Receipt")] public bool? AwaitingReceipt { get; set; }
    }
}

namespace Ems.Modules.Purchase.Infrastructure.Persistence
{
    /// <summary>Schema Purchase (PUR): đối tác, nhà cung cấp, nhu cầu, báo giá, đơn mua, nhận hàng, nghiệm thu, hóa đơn.</summary>
    public sealed class PurchaseDbContext(DbContextOptions<PurchaseDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), IPurchaseDbContext
    {
        public const string SchemaName = "Purchase";

        public override string Schema => SchemaName;

        public DbSet<Partner> Partners => Set<Partner>();
        public DbSet<Supplier> Suppliers => Set<Supplier>();
        public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
        public DbSet<PurchaseRequestLine> PurchaseRequestLines => Set<PurchaseRequestLine>();
        public DbSet<SupplierQuotation> SupplierQuotations => Set<SupplierQuotation>();
        public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
        public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
        public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
        public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
        public DbSet<ServiceAcceptance> ServiceAcceptances => Set<ServiceAcceptance>();
        public DbSet<SupplierInvoice> SupplierInvoices => Set<SupplierInvoice>();

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(PurchaseDbContext).Assembly);
    }

    public sealed class PurchaseDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<PurchaseDbContext>
    {
        protected override string Schema => PurchaseDbContext.SchemaName;

        protected override PurchaseDbContext Create(DbContextOptions<PurchaseDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class SupplierConfiguration
    {
        // Một vai trò nhà cung cấp mỗi đối tác.
        partial void ConfigureCustom(EntityTypeBuilder<Supplier> builder) => builder.HasIndex(x => new { x.CompanyId, x.PartnerId }).IsUnique();
    }

    internal sealed partial class PurchaseRequestConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<PurchaseRequest> builder) => builder.HasIndex(x => new { x.CompanyId, x.Number }).IsUnique();
    }

    internal sealed partial class PurchaseOrderLineConfiguration
    {
        // Mô tả là khóa của dòng qua các phiên bản (FR-PUR-004).
        partial void ConfigureCustom(EntityTypeBuilder<PurchaseOrderLine> builder) =>
            builder.HasIndex(x => new { x.CompanyId, x.PurchaseOrderId, x.Description }).IsUnique();
    }

    internal sealed partial class SupplierInvoiceConfiguration
    {
        // FR-FIN-006: tra trùng số hóa đơn theo nhà cung cấp (hóa đơn hủy giữ lại nên không unique).
        partial void ConfigureCustom(EntityTypeBuilder<SupplierInvoice> builder) => builder.HasIndex(x => new { x.CompanyId, x.SupplierId, x.Number });
    }
}
