using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Purchase.Application.Invoices;
using Ems.Modules.Purchase.Application.Orders;
using Ems.Modules.Purchase.Application.Requests;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Purchase.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Purchase.Application;

public interface IPurchaseDbContext : IUnitOfWork
{
    DbSet<Partner> Partners { get; }
    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseRequest> PurchaseRequests { get; }
    DbSet<PurchaseRequestLine> PurchaseRequestLines { get; }
    DbSet<SupplierQuotation> SupplierQuotations { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<PurchaseOrderLine> PurchaseOrderLines { get; }
    DbSet<GoodsReceipt> GoodsReceipts { get; }
    DbSet<GoodsReceiptLine> GoodsReceiptLines { get; }
    DbSet<ServiceAcceptance> ServiceAcceptances { get; }
    DbSet<SupplierInvoice> SupplierInvoices { get; }
}

/// <summary>
/// Mã quyền PUR (ma trận sổ 06: MAN "Xem; tạo đề nghị" phạm vi đơn vị; PUR "Xem tạo sửa trình" được giao). Nhận hàng, nghiệm thu, hóa đơn
/// tách quyền để giao cho người nhận/kế toán mua.
/// </summary>
public static class PurchasePermissions
{
    public const string PartnerRead = "PUR.Partner.Read";
    public const string PartnerManage = "PUR.Partner.Manage";

    public const string SupplierRead = "PUR.Supplier.Read";

    /// <summary>Tạo vai trò nhà cung cấp, ngừng/cho giao dịch, đánh giá (FR-PUR-007).</summary>
    public const string SupplierManage = "PUR.Supplier.Manage";

    public const string RequestRead = "PUR.PurchaseRequest.Read";
    public const string RequestCreate = "PUR.PurchaseRequest.Create";
    public const string RequestSubmit = "PUR.PurchaseRequest.Submit";

    /// <summary>Ghi báo giá, chọn báo giá kèm căn cứ (FR-PUR-003).</summary>
    public const string QuotationManage = "PUR.SupplierQuotation.Manage";

    public const string OrderRead = "PUR.PurchaseOrder.Read";
    public const string OrderManage = "PUR.PurchaseOrder.Manage";
    public const string OrderSubmit = "PUR.PurchaseOrder.Submit";

    /// <summary>Nhận hàng và nghiệm thu dịch vụ (FR-PUR-005).</summary>
    public const string ReceiptManage = "PUR.GoodsReceipt.Manage";

    /// <summary>Ghi và đối chiếu hóa đơn (FR-PUR-006).</summary>
    public const string InvoiceManage = "PUR.SupplierInvoice.Manage";

    /// <summary>Trình ngoại lệ hóa đơn ngoài dung sai.</summary>
    public const string InvoiceSubmit = "PUR.SupplierInvoice.Submit";

    public const string ReportRead = "PUR.PurchaseOrder.Report";
}

internal sealed class PurchasePermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(PurchasePermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>
/// Chính sách mua sắm cấu hình (chốt 2026-11-11), mục "Purchase" trong appsettings. Không gán mặc định pháp lý (UAT-067).
/// </summary>
public sealed class PurchaseOptions
{
    public const string SectionName = "Purchase";

    /// <summary>FR-PUR-003: bậc theo tổng dự toán nhu cầu → số báo giá còn hiệu lực tối thiểu. Không có bậc phù hợp = 1 (báo giá được chọn).</summary>
    public List<QuotationTier> QuotationPolicy { get; set; } = [];

    /// <summary>FR-PUR-006: dung sai đối chiếu hóa đơn = Absolute + Percent% × số tiền hóa đơn (mặc định 0).</summary>
    public MatchToleranceOptions MatchTolerance { get; set; } = new();

    public int RequiredQuotations(decimal estimatedTotal) =>
        QuotationPolicy.Where(t => estimatedTotal >= t.MinAmount).Select(t => t.MinQuotations).DefaultIfEmpty(1).Max();
}

public sealed class QuotationTier
{
    public decimal MinAmount { get; set; }
    public int MinQuotations { get; set; } = 1;
}

public sealed class MatchToleranceOptions
{
    public decimal Percent { get; set; }
    public decimal Absolute { get; set; }

    public decimal For(decimal invoiceAmount) => Absolute + Math.Round(invoiceAmount * Percent / 100m, 4, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Phạm vi PUR: nhu cầu theo đơn vị (Department) hoặc người lập (Self); đơn mua, nhận hàng, hóa đơn theo nhu cầu gốc trong phạm vi hoặc người lập.
/// Company = mọi hồ sơ.
/// </summary>
internal sealed class PurAccess(IPermissionService permissions, ICurrentUser currentUser)
{
    public sealed record Scope(IReadOnlyCollection<Guid> Departments, Guid UserId);

    public async Task<Scope?> ScopeAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;
        return new Scope(scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet(),
            currentUser.UserId);
    }

    public async Task<bool> CanAccessRequestAsync(string permissionCode, PurchaseRequest request, CancellationToken cancellationToken) =>
        await ScopeAsync(permissionCode, cancellationToken) is not { } scope
        || scope.Departments.Contains(request.DepartmentId) || request.CreatedByUserId == scope.UserId;

    public async Task<bool> CanAccessOrderAsync(IPurchaseDbContext db, string permissionCode, PurchaseOrder order, CancellationToken cancellationToken)
    {
        if (await ScopeAsync(permissionCode, cancellationToken) is not { } scope) return true;
        if (order.CreatedByUserId == scope.UserId) return true;
        var department = await db.PurchaseRequests.AsNoTracking().Where(r => r.Id == order.PurchaseRequestId).Select(r => (Guid?)r.DepartmentId)
            .FirstOrDefaultAsync(cancellationToken);
        return department is { } d && scope.Departments.Contains(d);
    }
}

/// <summary>Hồ sơ PUR làm nguồn liên kết đa loại (SYS Workflow_Instance).</summary>
internal sealed class PurchaseResourceAccess(string type, string permission, Func<IPurchaseDbContext, Guid, Task<bool>> exists, IPurchaseDbContext db,
    IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => exists(db, resourceId);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(permission, cancellationToken) && await exists(db, resourceId);
}

public static class DependencyInjection
{
    public static IServiceCollection AddPurchaseApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, PurchaseDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddOptions<PurchaseOptions>();
        services.AddScoped<IPurchaseModuleApi, PurchaseModuleApi>();
        services.AddScoped<PurAccess>();
        services.AddScoped<OrderBook>();
        services.AddScoped<InvoiceTransfer>();

        services.AddScoped<RequestWorkflow>();
        services.AddScoped<OrderWorkflow>();
        services.AddScoped<InvoiceWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<RequestWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<RequestWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<OrderWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<OrderWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<InvoiceWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<InvoiceWorkflow>());

        AddAccess(services, RequestWorkflow.Type, PurchasePermissions.RequestRead, (db, id) => db.PurchaseRequests.AnyAsync(r => r.Id == id));
        AddAccess(services, OrderWorkflow.Type, PurchasePermissions.OrderRead, (db, id) => db.PurchaseOrders.AnyAsync(o => o.Id == id));
        AddAccess(services, InvoiceWorkflow.Type, PurchasePermissions.InvoiceManage, (db, id) => db.SupplierInvoices.AnyAsync(i => i.Id == id));
        return services;
    }

    private static void AddAccess(IServiceCollection services, string type, string permission, Func<IPurchaseDbContext, Guid, Task<bool>> exists) =>
        services.AddScoped<IResourceAccessProvider>(sp =>
            new PurchaseResourceAccess(type, permission, exists, sp.GetRequiredService<IPurchaseDbContext>(), sp.GetRequiredService<IPermissionService>()));
}
