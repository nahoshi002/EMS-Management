using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Settings;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Asset.Infrastructure;
using Ems.Modules.Communication.Infrastructure;
using Ems.Modules.TimeAttendance.Infrastructure;
using Ems.Modules.Documents.Infrastructure;
using Ems.Modules.HumanResource.Infrastructure;
using Ems.Modules.Organization.Infrastructure;
using Ems.Modules.Platform.Infrastructure;
using Ems.Modules.Security.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);
// Cài trên Windows Server (hướng dẫn 22): chạy được như Windows Service "EMS Worker"; ngoài dịch vụ (console, Docker) không ảnh hưởng.
builder.Services.AddWindowsService(o => o.ServiceName = "EMS Worker");
// Module cấu hình (2026-11-23): tham số sửa trên màn hình – Worker kiểm tra thay đổi mỗi 30 giây.
builder.Configuration.AddEmsDatabaseSettings();

// Mỗi việc Outbox chạy với công ty và người phát sinh sự kiện (bộ lọc Company_ID, dấu vết) – OutboxProcessor đặt giá trị.
builder.Services.AddScoped<BackgroundCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<BackgroundCurrentUser>());

builder.Services.AddEmsApplicationCore();
builder.Services.AddEmsInfrastructureCore(builder.Configuration);

// Cùng danh sách phân hệ với Ems.Api, chỉ nạp dịch vụ. Bộ xử lý Outbox do phân hệ đăng ký
// (vd SYS: WorkflowInstanceCompleted → phân hệ sở hữu hồ sơ áp kết quả duyệt).
IModule[] modules =
[
    new OrganizationModule(),
    new SecurityModule(),
    new HumanResourceModule(),
    new DocumentsModule(),
    new PlatformModule(),
    new AssetModule(),
    new CommunicationModule(),
    new TimeAttendanceModule(),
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
foreach (var module in modules) module.AddServices(builder.Services, builder.Configuration);
// Dọn token/ủy quyền OIDC hết hạn quá 30 ngày (ADR-0006, chốt 2026-11-22) – chỉ Worker chạy.
Ems.Modules.Security.Infrastructure.Auth.OidcTokenPruningSetup.AddEmsOidcTokenPruning(builder.Services, builder.Configuration);

builder.Services.AddHostedService<OutboxProcessor>();
// Tác vụ định kỳ của phân hệ (vd nhắc hạn giấy thiết bị FR-EQC-011) – chỉ Worker chạy.
builder.Services.AddHostedService<Ems.BuildingBlocks.Infrastructure.Jobs.ScheduledJobRunner>();
// Ký số VNPT SmartCA (2026-11-28): lượt ký chờ người ký xác nhận trên app tới vài phút – tiến trình riêng, không chặn tác vụ định kỳ.
builder.Services.AddHostedService<Ems.Modules.Platform.Infrastructure.Signing.SigningProcessor>();

builder.Build().Run();