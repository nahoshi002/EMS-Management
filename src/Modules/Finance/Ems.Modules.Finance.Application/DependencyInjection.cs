using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Finance.Application.Budgets;
using Ems.Modules.Finance.Application.Payments;
using Ems.Modules.Finance.Application.Requests;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Finance.Application;

/// <summary>Hồ sơ FIN làm nguồn liên kết đa loại (SYS Workflow_Instance): ngân sách theo quyền đọc ngân sách, đề nghị theo quyền đọc đề nghị.</summary>
internal sealed class FinanceResourceAccess(string type, string permission, Func<IFinanceDbContext, Guid, Task<bool>> exists, IFinanceDbContext db,
    IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => exists(db, resourceId);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(permission, cancellationToken) && await exists(db, resourceId);
}

public static class DependencyInjection
{
    public static IServiceCollection AddFinanceApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, FinanceDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<FinAccess>();
        services.AddScoped<BudgetLedger>();
        services.AddScoped<Ems.Modules.Finance.Contracts.IFinanceModuleApi, FinanceModuleApi>();

        services.AddScoped<BudgetWorkflow>();
        services.AddScoped<FinanceRequestWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<BudgetWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<BudgetWorkflow>());
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<FinanceRequestWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<FinanceRequestWorkflow>());

        AddAccess(services, BudgetWorkflow.Type, FinancePermissions.BudgetRead, (db, id) => db.Budgets.AnyAsync(b => b.Id == id));
        AddAccess(services, FinanceRequestWorkflow.Type, FinancePermissions.RequestRead, (db, id) => db.FinanceRequests.AnyAsync(r => r.Id == id));
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// Cột đơn vị/nhân viên/đối tác là cột tham chiếu: ID được thay bằng tên qua bộ tra tên (IExportNameLookup).
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        static bool Flag(ExportFilters f, string name) => string.Equals(f.Text(name), "true", StringComparison.OrdinalIgnoreCase);

        services.AddListExport<BudgetDto>("Budget", FinancePermissions.BudgetRead, ["Search", "Code", "Status"],
            (f, page) =>
            {
                var status = f.Enum<BudgetStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListBudgetsQuery(page, f.Text("Code"), status.Value, f.Text("Search")));
            },
            ListExports.Col<BudgetDto>("Mã", r => r.Code),
            ListExports.Col<BudgetDto>("Phiên bản", r => r.VersionNumber, CellKind.Number),
            ListExports.Ref<BudgetDto>("Đơn vị", r => r.DepartmentId, RefKinds.Department),
            ListExports.Col<BudgetDto>("Từ ngày", r => r.StartDate, CellKind.Date),
            ListExports.Col<BudgetDto>("Đến ngày", r => r.EndDate, CellKind.Date),
            ListExports.Col<BudgetDto>("Tiền tệ", r => r.CurrencyCode),
            ListExports.Col<BudgetDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<FinanceRequestDto>("Finance_Request", FinancePermissions.RequestRead,
            ["Search", "Type", "Status", "Employee_ID", "Partner_ID", "Unpaid"],
            (f, page) =>
            {
                var type = f.Enum<FinanceRequestType>("Type");
                if (type.IsFailure) return type.Error;
                var status = f.Enum<FinanceRequestStatus>("Status");
                if (status.IsFailure) return status.Error;
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var partner = f.Guid("Partner_ID");
                if (partner.IsFailure) return partner.Error;
                return ListExports.Paged(new ListFinanceRequestsQuery(page, type.Value, status.Value, employee.Value, partner.Value, f.Text("Search"),
                    Flag(f, "Unpaid")));
            },
            ListExports.Col<FinanceRequestDto>("Loại đề nghị", r => r.Type switch
            {
                "Payment_Request" => "Đề nghị chi",
                "Receipt_Request" => "Đề nghị thu",
                "Advance" => "Tạm ứng",
                "Advance_Settlement" => "Quyết toán tạm ứng",
                _ => r.Type,
            }),
            ListExports.Ref<FinanceRequestDto>("Nhân viên", r => r.EmployeeId, RefKinds.Employee),
            ListExports.Ref<FinanceRequestDto>("Đối tác", r => r.PartnerId, RefKinds.Partner),
            ListExports.Col<FinanceRequestDto>("Số tiền", r => r.Amount, CellKind.Number),
            ListExports.Col<FinanceRequestDto>("Tiền tệ", r => r.CurrencyCode),
            ListExports.Col<FinanceRequestDto>("Hạn thanh toán", r => r.DueDate, CellKind.Date),
            // Đề nghị thu: nhãn theo ngữ cảnh như màn hình (vi.shared.receiptStatus).
            ListExports.Col<FinanceRequestDto>("Trạng thái", r => (r.Type, r.Status) switch
            {
                ("Receipt_Request", "Partially_Paid") => "Thu một phần",
                ("Receipt_Request", "Paid") => "Đã thu đủ",
                _ => StatusLabels.Of(r.Status),
            }),
            ListExports.Col<FinanceRequestDto>("Tạo lúc", r => r.CreatedAt, CellKind.DateTime));

        services.AddListExport<PaymentDto>("Payment", FinancePermissions.PaymentRead, ["Search", "Finance_Request_ID", "Status"],
            (f, page) =>
            {
                var request = f.Guid("Finance_Request_ID");
                if (request.IsFailure) return request.Error;
                var status = f.Enum<PaymentStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListPaymentsQuery(page, request.Value, status.Value, f.Text("Search")));
            },
            ListExports.Col<PaymentDto>("Mã tham chiếu", r => r.Reference),
            ListExports.Col<PaymentDto>("Số tiền", r => r.Amount, CellKind.Number),
            ListExports.Col<PaymentDto>("Tiền tệ", r => r.CurrencyCode),
            ListExports.Col<PaymentDto>("Thời điểm", r => r.OccurredAt, CellKind.DateTime),
            ListExports.Col<PaymentDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<DebtBalanceDto>("Debt", FinancePermissions.DebtRead, ["Search", "Partner_ID", "Type", "Status", "Overdue"],
            (f, page) =>
            {
                var partner = f.Guid("Partner_ID");
                if (partner.IsFailure) return partner.Error;
                var type = f.Enum<DebtType>("Type");
                if (type.IsFailure) return type.Error;
                var status = f.Enum<DebtStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListDebtsQuery(page, partner.Value, type.Value, status.Value, f.Text("Search"), Flag(f, "Overdue")));
            },
            ListExports.Col<DebtBalanceDto>("Loại công nợ", r => r.Debt.Type switch
            {
                "Receivable" => "Phải thu",
                "Payable" => "Phải trả",
                _ => r.Debt.Type,
            }),
            ListExports.Ref<DebtBalanceDto>("Đối tác", r => r.Debt.PartnerId, RefKinds.Partner),
            ListExports.Col<DebtBalanceDto>("Chứng từ nguồn", r => $"{r.Debt.SourceType} {r.Debt.SourceId}"),
            ListExports.Col<DebtBalanceDto>("Số tiền", r => r.Debt.Amount, CellKind.Number),
            ListExports.Col<DebtBalanceDto>("Số dư", r => r.Balance, CellKind.Number),
            ListExports.Col<DebtBalanceDto>("Tiền tệ", r => r.Debt.CurrencyCode),
            ListExports.Col<DebtBalanceDto>("Hạn thanh toán", r => r.Debt.DueDate, CellKind.Date),
            ListExports.Col<DebtBalanceDto>("Quá hạn (ngày)", r => r.DaysOverdue > 0 ? r.DaysOverdue : null, CellKind.Number),
            ListExports.Col<DebtBalanceDto>("Trạng thái", r => StatusLabels.Of(r.Debt.Status)));
    }

    private static void AddAccess(IServiceCollection services, string type, string permission, Func<IFinanceDbContext, Guid, Task<bool>> exists) =>
        services.AddScoped<IResourceAccessProvider>(sp =>
            new FinanceResourceAccess(type, permission, exists, sp.GetRequiredService<IFinanceDbContext>(), sp.GetRequiredService<IPermissionService>()));
}
