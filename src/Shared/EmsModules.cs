using Ems.BuildingBlocks.Web.Modules;

namespace Ems.Hosting;

/// <summary>
/// Danh sách phân hệ của hệ thống – API và Worker cùng dùng (gộp 2026-11-29). Phân hệ có mặt ở API mà thiếu ở Worker thì bộ xử lý Outbox và việc định kỳ
/// của nó không bao giờ chạy (sự kiện bị đánh dấu xong mà không xử lý). Tách dịch vụ sau này: tạo host mới và chọn tập con của danh sách này.
/// </summary>
internal static class EmsModules
{
    public static IModule[] All() =>
    [
        new Ems.Modules.Organization.Infrastructure.OrganizationModule(),
        new Ems.Modules.Security.Infrastructure.SecurityModule(),
        new Ems.Modules.HumanResource.Infrastructure.HumanResourceModule(),
        new Ems.Modules.Documents.Infrastructure.DocumentsModule(),
        new Ems.Modules.Platform.Infrastructure.PlatformModule(),
        new Ems.Modules.Asset.Infrastructure.AssetModule(),
        new Ems.Modules.Communication.Infrastructure.CommunicationModule(),
        new Ems.Modules.TimeAttendance.Infrastructure.TimeAttendanceModule(),
        new Ems.Modules.Payroll.Infrastructure.PayrollModule(),
        new Ems.Modules.Purchase.Infrastructure.PurchaseModule(),
        new Ems.Modules.Finance.Infrastructure.FinanceModule(),
        new Ems.Modules.Inventory.Infrastructure.InventoryModule(),
        new Ems.Modules.Projects.Infrastructure.ProjectsModule(),
        new Ems.Modules.Customers.Infrastructure.CustomersModule(),
        new Ems.Modules.Cases.Infrastructure.CasesModule(),
        new Ems.Modules.Risks.Infrastructure.RisksModule(),
        new Ems.Modules.Training.Infrastructure.TrainingModule(),
    ];
}
