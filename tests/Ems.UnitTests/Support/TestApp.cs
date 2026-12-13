using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Infrastructure.Files;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Asset.Application;
using Ems.Modules.Asset.Infrastructure.Persistence;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Infrastructure.Persistence;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Infrastructure.Persistence;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.Extensions.Options;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Ems.Modules.Organization.Application;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Infrastructure.Persistence;
using Ems.Modules.Security.Application;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Infrastructure.Persistence;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Support;

public sealed class FakeCurrentUser : ICurrentUser
{
    public bool IsAuthenticated { get; set; } = true;
    public Guid UserId { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; } = Guid.NewGuid();
    public string? LoginName { get; set; } = "tester";
}

public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Giá trị cấu hình hệ thống trong test (vd Workflow:GlobalMode, Document:SigningMode).</summary>
public sealed class TestSettings : Ems.BuildingBlocks.Application.Settings.ISettingsReloader
{
    public Dictionary<string, string?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Reload() { }

    public IReadOnlyCollection<string> StoredKeys() => Values.Keys;

    public string? Current(string key) => Values.GetValueOrDefault(key);
}

public sealed class FakePermissionService : IPermissionService
{
    public bool AllowAll { get; set; } = true;
    public HashSet<string> Granted { get; } = [];

    /// <summary>Quyền bị thu hồi dù AllowAll.</summary>
    public HashSet<string> Denied { get; } = [];

    /// <summary>Phạm vi riêng theo mã quyền; mặc định Company.</summary>
    public Dictionary<string, List<PermissionScope>> Scopes { get; } = [];

    private bool Has(string code) => !Denied.Contains(code) && (AllowAll || Granted.Contains(code) || Scopes.ContainsKey(code));

    public Task<bool> HasPermissionAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        Task.FromResult(Has(permissionCode));

    public Task<IReadOnlyList<PermissionScope>> GetScopesAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PermissionScope>>(
            !Has(permissionCode) ? []
            : Scopes.TryGetValue(permissionCode, out var scopes) ? scopes
            : [new PermissionScope(ScopeTypes.Company, null)]);

    public Task<IReadOnlyCollection<string>> GetGrantedCodesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<string>>(Granted.ToList());
}

public sealed class RecordingAccessDeniedRecorder : IAccessDeniedRecorder
{
    public List<(string Resource, string Permission)> Records { get; } = [];

    public Task RecordAsync(string resource, string permissionCode, CancellationToken cancellationToken = default)
    {
        Records.Add((resource, permissionCode));
        return Task.CompletedTask;
    }

    /// <summary>LN-C17: lượt "ngoài phạm vi" (hồ sơ có thật, API trả 404).</summary>
    public List<(string Resource, Guid ResourceId, string Permission)> OutOfScope { get; } = [];

    public Task RecordOutOfScopeAsync(string resource, Guid resourceId, string permissionCode, CancellationToken cancellationToken = default)
    {
        OutOfScope.Add((resource, resourceId, permissionCode));
        return Task.CompletedTask;
    }
}

public sealed class FakeEmailSender : IEmailSender
{
    public List<EmailEnvelope> Sent { get; } = [];

    /// <summary>Kết quả trả cho các lần gửi kế tiếp; hết hàng → Accepted.</summary>
    public Queue<EmailSendOutcome> Results { get; } = new();

    public Task<EmailSendResult> SendAsync(EmailEnvelope envelope, CancellationToken cancellationToken)
    {
        Sent.Add(envelope);
        var outcome = Results.Count > 0 ? Results.Dequeue() : EmailSendOutcome.Accepted;
        return Task.FromResult(new EmailSendResult(outcome, outcome == EmailSendOutcome.Accepted ? $"<{envelope.MessageId:N}@test>" : null,
            outcome switch { EmailSendOutcome.TransientFailure => "421", EmailSendOutcome.PermanentFailure => "550", _ => null }));
    }
}

public sealed class FixedCorrelation : ICorrelationContext
{
    public string CorrelationId => "test-correlation";
}

/// <summary>
/// Dựng pipeline thật (Sender + behaviors + handler) của ORG và IAM trên EF InMemory.
/// Mỗi lần gửi dùng một scope mới như một yêu cầu HTTP.
/// </summary>
public sealed class TestApp : IDisposable
{
    private readonly ServiceProvider _provider;

    public TestApp(bool useRealPermissionService = false, Action<IServiceCollection>? configure = null)
    {
        var databaseName = Guid.NewGuid().ToString();
        var databaseRoot = new InMemoryDatabaseRoot();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<ICurrentUser>(User);
        services.AddSingleton<ICorrelationContext, FixedCorrelation>();
        services.AddSingleton<IAccessDeniedRecorder>(Denied);
        services.AddScoped<EmsDbContextServices>();

        services.AddDbContext<OrganizationDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<IOrganizationDbContext>(sp => sp.GetRequiredService<OrganizationDbContext>());
        services.AddDbContext<SecurityDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<ISecurityDbContext>(sp => sp.GetRequiredService<SecurityDbContext>());

        services.AddDbContext<HumanResourceDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<IHumanResourceDbContext>(sp => sp.GetRequiredService<HumanResourceDbContext>());

        services.AddDbContext<DocumentsDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<IDocumentsDbContext>(sp => sp.GetRequiredService<DocumentsDbContext>());

        // Kho tệp thật (ADR-0005) trên thư mục tạm riêng của mỗi TestApp.
        services.AddSingleton<IFileStore>(new LocalFileStore(Options.Create(new LocalFileStoreOptions { RootPath = FileRoot })));
        // Khóa cấp số tự sinh (NFR-PERF-001): CSDL InMemory → chạy thẳng; tranh chấp thật kiểm ở Ems.IntegrationTests (SQL Server).
        services.AddSingleton<Ems.BuildingBlocks.Application.Persistence.ISerialNumberLock, Ems.BuildingBlocks.Infrastructure.Persistence.SqlServerSerialNumberLock>();
        services.AddSingleton<Ems.BuildingBlocks.Application.Persistence.IExclusiveSection, Ems.BuildingBlocks.Infrastructure.Persistence.SqlServerExclusiveSection>();
        services.AddScoped<Ems.BuildingBlocks.Application.Persistence.IModuleTransaction, Ems.BuildingBlocks.Infrastructure.Persistence.SqlServerModuleTransaction>();
        // Tệp Office (2026-11-23): bộ ghi xlsx/pdf và đọc xlsx thật.
        services.AddOptions<Ems.BuildingBlocks.Infrastructure.Documents.PdfFontOptions>();
        services.AddSingleton<Ems.BuildingBlocks.Application.Exports.ITabularDocumentWriter, Ems.BuildingBlocks.Infrastructure.Documents.OfficeDocumentWriter>();
        services.AddSingleton<Ems.BuildingBlocks.Application.Exports.ISpreadsheetReader, Ems.BuildingBlocks.Infrastructure.Documents.ClosedXmlSpreadsheetReader>();
        services.AddOptions<Ems.BuildingBlocks.Application.Exports.ReportHeaderOptions>();
        services.AddScoped<Ems.BuildingBlocks.Application.Exports.IReportHeaderBuilder, Ems.BuildingBlocks.Infrastructure.Documents.ReportHeaderBuilder>();

        services.AddEmsApplicationCore();
        services.AddOrganizationApplication();
        services.AddSecurityApplication();
        services.AddSingleton<Ems.Modules.Security.Application.Credentials.IPasswordHasher, TestPasswordHasher>(); // KT-01: băm thật (PBKDF2) kiểm ở IntegrationTests
        services.AddHumanResourceApplication();
        // Xác thực CCCD (2026-12-06): đọc QR/ghép ảnh bằng OpenCV thật (ảnh QR tổng hợp ở HumanResource/Fixtures).
        services.AddSingleton<Ems.Modules.HumanResource.Application.Personnel.IIdentityImageTools,
            Ems.Modules.HumanResource.Infrastructure.Identity.OpenCvIdentityImageTools>();
        services.AddDocumentsApplication();
        services.AddDbContext<PlatformDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<IPlatformDbContext>(sp => sp.GetRequiredService<PlatformDbContext>());
        services.AddPlatformApplication();
        services.AddDbContext<AssetDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<IAssetDbContext>(sp => sp.GetRequiredService<AssetDbContext>());
        services.AddAssetApplication();
        services.AddDbContext<CommunicationDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<ICommunicationDbContext>(sp => sp.GetRequiredService<CommunicationDbContext>());
        services.AddCommunicationApplication();
        // Kênh SMS / Zalo (chốt 2026-11-14): bật cả hai kênh với nhà cung cấp giả lập ghi nhớ tin đã gửi.
        services.Configure<Ems.Modules.Communication.Application.Channels.ChannelOptions>(o => { o.Sms.Mode = "Fake"; o.Zalo.Mode = "Fake"; });
        services.AddSingleton<Ems.Modules.Communication.Application.Channels.IChannelProvider>(new FakeChannelProvider(Ems.Modules.Communication.Domain.ChannelMessageChannel.Sms));
        services.AddSingleton<Ems.Modules.Communication.Application.Channels.IChannelProvider>(new FakeChannelProvider(Ems.Modules.Communication.Domain.ChannelMessageChannel.Zalo));
        services.AddSingleton<Ems.Modules.Communication.Application.Channels.IChannelProvider>(
            new FakeChannelProvider(Ems.Modules.Communication.Domain.ChannelMessageChannel.Zalo_Template));
        // Zalo OA (2026-11-23): dịch vụ Infrastructure thật (mã hóa token, OAuth, OpenAPI); test Zalo thay IHttpClientFactory bằng máy chủ Zalo giả lập.
        services.AddHttpClient();
        services.AddSingleton<Ems.Modules.Communication.Application.Channels.IZaloTokenProtector, Ems.Modules.Communication.Infrastructure.Sending.ZaloTokenProtector>();
        services.AddScoped<Ems.Modules.Communication.Application.Channels.IZaloOAuthClient, Ems.Modules.Communication.Infrastructure.Sending.ZaloOAuthClient>();
        services.AddScoped<Ems.Modules.Communication.Application.Channels.IZaloOpenApi, Ems.Modules.Communication.Infrastructure.Sending.ZaloOpenApiClient>();
        services.AddDbContext<Ems.Modules.TimeAttendance.Infrastructure.Persistence.TimeDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.TimeAttendance.Application.ITimeDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.TimeAttendance.Infrastructure.Persistence.TimeDbContext>());
        Ems.Modules.TimeAttendance.Application.DependencyInjection.AddTimeAttendanceApplication(services);
        // Chấm công khuôn mặt (2026-12-06): mặc định tắt; quy tắc kiểm ở FacePunchRulesTests, OpenCV thật ở OpenCvFaceAnalyzerTests, luồng API ở IntegrationTests.
        services.AddSingleton<Ems.Modules.TimeAttendance.Application.MobilePunches.IFaceAnalyzer, NoFaceAnalyzer>();
        // Kết nối máy chấm công qua IP (chốt 2026-11-23): dùng trình kết nối TCP thật, kiểm thử với máy giả lập trên 127.0.0.1.
        services.AddScoped<Ems.Modules.TimeAttendance.Application.TimeClocks.ITimeClockConnector,
            Ems.Modules.TimeAttendance.Infrastructure.TimeClocks.ZkTcpConnector>();
        services.AddDbContext<Ems.Modules.Payroll.Infrastructure.Persistence.PayrollDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Payroll.Application.IPayrollDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Payroll.Infrastructure.Persistence.PayrollDbContext>());
        Ems.Modules.Payroll.Application.DependencyInjection.AddPayrollApplication(services);
        // Kết nối ngân hàng (bước 7 – 2026-12-06): ngân hàng giả điều khiển được; BankGateway thật kiểm ở BankGatewayTests.
        services.AddSingleton<Ems.BuildingBlocks.Application.Banking.IBankGateway>(Bank);
        services.AddDbContext<Ems.Modules.Purchase.Infrastructure.Persistence.PurchaseDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Purchase.Application.IPurchaseDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Purchase.Infrastructure.Persistence.PurchaseDbContext>());
        Ems.Modules.Purchase.Application.DependencyInjection.AddPurchaseApplication(services);
        services.AddDbContext<Ems.Modules.Finance.Infrastructure.Persistence.FinanceDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Finance.Application.IFinanceDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Finance.Infrastructure.Persistence.FinanceDbContext>());
        Ems.Modules.Finance.Application.DependencyInjection.AddFinanceApplication(services);
        services.AddDbContext<Ems.Modules.Inventory.Infrastructure.Persistence.InventoryDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Inventory.Application.IInventoryDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Inventory.Infrastructure.Persistence.InventoryDbContext>());
        Ems.Modules.Inventory.Application.DependencyInjection.AddInventoryApplication(services);
        // Bộ xử lý Outbox thật của AST/INV (rà soát 2026-12-11: B9, C8, C10, C11) – chạy qua RunOutboxAsync.
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler,
            Ems.Modules.Inventory.Infrastructure.StockCountReservationShortageHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler,
            Ems.Modules.Asset.Infrastructure.GoodsReceiptEquipmentReceivedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler,
            Ems.Modules.Asset.Infrastructure.EquipmentBookingsAffectedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler,
            Ems.Modules.Asset.Infrastructure.RecertificationRequestedHandler>();
        services.AddDbContext<Ems.Modules.Projects.Infrastructure.Persistence.ProjectsDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Projects.Application.IProjectsDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Projects.Infrastructure.Persistence.ProjectsDbContext>());
        Ems.Modules.Projects.Application.DependencyInjection.AddProjectsApplication(services);
        services.AddDbContext<Ems.Modules.Customers.Infrastructure.Persistence.CustomersDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Customers.Application.ICustomersDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Customers.Infrastructure.Persistence.CustomersDbContext>());
        Ems.Modules.Customers.Application.DependencyInjection.AddCustomersApplication(services);
        services.Configure<Ems.Modules.Customers.Application.CrmOptions>(o => o.OpportunityStages = ["Tiep_Can", "Bao_Gia", "Dam_Phan"]);
        services.Configure<Ems.Modules.Customers.Application.Care.CareSurveyOptions>(o => o.PublicBaseUrl = "https://ems.test/survey");
        services.AddDbContext<Ems.Modules.Cases.Infrastructure.Persistence.CasesDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Cases.Application.ICasesDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Cases.Infrastructure.Persistence.CasesDbContext>());
        Ems.Modules.Cases.Application.DependencyInjection.AddCasesApplication(services);
        services.Configure<Ems.Modules.Cases.Application.CaseOptions>(o =>
        {
            o.Types = ["Khieu_Nai", "Phan_Anh", "Yeu_Cau"];
            o.Priorities = [new() { Code = "Thuong", SlaPolicyCode = "SLA-THUONG" }, new() { Code = "Khan", SlaPolicyCode = "SLA-KHAN" }];
            o.CauseCategories = ["Quy_Trinh", "Con_Nguoi", "Thiet_Bi"];
        });
        services.AddDbContext<Ems.Modules.Risks.Infrastructure.Persistence.RisksDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Risks.Application.IRisksDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Risks.Infrastructure.Persistence.RisksDbContext>());
        Ems.Modules.Risks.Application.DependencyInjection.AddRisksApplication(services);
        services.Configure<Ems.Modules.Risks.Application.RiskOptions>(o =>
        {
            o.CurrentCriteriaVersion = "TC-2026";
            o.Criteria =
            [
                new()
                {
                    Version = "TC-2026", LikelihoodMax = 5, ImpactMax = 5,
                    Levels = [new() { Code = "Thap", MaxScore = 4, Acceptable = true }, new() { Code = "Trung_Binh", MaxScore = 9, Acceptable = true },
                        new() { Code = "Cao", MaxScore = 25, Acceptable = false }],
                },
            ];
        });
        services.AddDbContext<Ems.Modules.Training.Infrastructure.Persistence.TrainingDbContext>(o => o.UseInMemoryDatabase(databaseName, databaseRoot));
        services.AddScoped<Ems.Modules.Training.Application.ITrainingDbContext>(sp =>
            sp.GetRequiredService<Ems.Modules.Training.Infrastructure.Persistence.TrainingDbContext>());
        Ems.Modules.Training.Application.DependencyInjection.AddTrainingApplication(services);
        services.Configure<Ems.Modules.HumanResource.Application.Personnel.PersonnelOptions>(o =>
        {
            o.ContractTypes = ["Xac_Dinh_Thoi_Han", "Khong_Xac_Dinh_Thoi_Han", "Phu_Luc"];
            o.DecisionTypes =
            [
                new() { Code = "Chinh_Thuc", Confirmation = true }, new() { Code = "Khen_Thuong", Restricted = true }, new() { Code = "Ky_Luat", Restricted = true },
                new() { Code = "Nghi_Viec", Termination = true },
            ];
            o.OnboardingTasks =
            [
                new() { Type = "Cap_Tai_Khoan", OwnerRoleCode = "ADMIN", DueDaysAfterStart = 1 },
                new() { Type = "Huong_Dan_Noi_Quy", DueDaysAfterStart = 7 },
            ];
            o.OffboardingTasks =
            [
                new() { Type = "Thu_Hoi_Thiet_Bi", OwnerRoleCode = "EQM", DueDaysAfterEffective = 0 },
                new() { Type = "Quyet_Toan_Tam_Ung", OwnerRoleCode = "FIN", DueDaysAfterEffective = 3 },
            ];
        });
        services.AddSingleton(Email);
        services.AddSingleton<IEmailSender>(Email);
        services.Configure<DocumentOptions>(o => o.MaxFileSizeBytes = MaxFileSizeBytes);
        if (!useRealPermissionService) services.AddSingleton<IPermissionService>(Permissions);

        // Cấu hình đang áp dụng (trình duyệt / trình ký – ADR-0010): giá trị đặt trong test qua TestApp.Settings.
        services.AddSingleton<Ems.BuildingBlocks.Application.Settings.ISettingsReloader>(Settings);

        // LN-C17: hồ sơ có thật ngoài phạm vi → "Access_Denied"; InMemory tra theo mô hình EF của các DbContext phân hệ.
        services.AddSingleton(new TestDbContextTypes(services
            .Where(d => typeof(DbContext).IsAssignableFrom(d.ServiceType) && d.ServiceType != typeof(DbContext))
            .Select(d => d.ServiceType).Distinct().ToList()));
        services.AddScoped<IRecordExistence, InMemoryRecordExistence>();
        configure?.Invoke(services);
        _provider = services.BuildServiceProvider(validateScopes: true);
    }

    public FakeCurrentUser User { get; } = new();

    public FakeBankGateway Bank { get; } = new();
    public FixedClock Clock { get; } = new(new DateTimeOffset(2026, 11, 10, 3, 0, 0, TimeSpan.Zero));
    public FakePermissionService Permissions { get; } = new();

    public TestSettings Settings { get; } = new();
    public RecordingAccessDeniedRecorder Denied { get; } = new();

    /// <summary>Thư mục kho tệp của lần chạy test này; xóa khi Dispose.</summary>
    public string FileRoot { get; } = Path.Combine(Path.GetTempPath(), "ems-tests", Guid.NewGuid().ToString("N"));

    public const long MaxFileSizeBytes = 64 * 1024;

    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request) where TResponse : Result
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    /// <summary>Scope tự quản (vd hai giao dịch song song cùng đọc trước khi ghi).</summary>
    public AsyncServiceScope CreateScope() => _provider.CreateAsyncScope();

    /// <summary>Thao tác trực tiếp trên DbContext trong scope riêng (chuẩn bị dữ liệu, kiểm tra kết quả).</summary>
    public async Task<T> WithScope<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public Task<T> Org<T>(Func<OrganizationDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<OrganizationDbContext>()));

    public Task<T> Sec<T>(Func<SecurityDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<SecurityDbContext>()));

    public Task<T> Hr<T>(Func<HumanResourceDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<HumanResourceDbContext>()));

    public Task<T> Doc<T>(Func<DocumentsDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<DocumentsDbContext>()));

    public Task<T> Sys<T>(Func<PlatformDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<PlatformDbContext>()));

    public Task<T> Asset<T>(Func<AssetDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<AssetDbContext>()));

    public Task<T> Time<T>(Func<Ems.Modules.TimeAttendance.Infrastructure.Persistence.TimeDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.TimeAttendance.Infrastructure.Persistence.TimeDbContext>()));

    public Task<T> Pay<T>(Func<Ems.Modules.Payroll.Infrastructure.Persistence.PayrollDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Payroll.Infrastructure.Persistence.PayrollDbContext>()));

    public Task<T> Fin<T>(Func<Ems.Modules.Finance.Infrastructure.Persistence.FinanceDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Finance.Infrastructure.Persistence.FinanceDbContext>()));

    public Task<T> Inv<T>(Func<Ems.Modules.Inventory.Infrastructure.Persistence.InventoryDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Inventory.Infrastructure.Persistence.InventoryDbContext>()));

    public Task<T> Prj<T>(Func<Ems.Modules.Projects.Infrastructure.Persistence.ProjectsDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Projects.Infrastructure.Persistence.ProjectsDbContext>()));

    public Task<T> Cases<T>(Func<Ems.Modules.Cases.Infrastructure.Persistence.CasesDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Cases.Infrastructure.Persistence.CasesDbContext>()));

    public Task<T> Rsk<T>(Func<Ems.Modules.Risks.Infrastructure.Persistence.RisksDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Risks.Infrastructure.Persistence.RisksDbContext>()));

    public Task<T> Trn<T>(Func<Ems.Modules.Training.Infrastructure.Persistence.TrainingDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Training.Infrastructure.Persistence.TrainingDbContext>()));

    public Task<T> Crm<T>(Func<Ems.Modules.Customers.Infrastructure.Persistence.CustomersDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<Ems.Modules.Customers.Infrastructure.Persistence.CustomersDbContext>()));

    /// <summary>
    /// Giả lập Worker cho một loại sự kiện: chạy bộ xử lý Outbox đã đăng ký (IOutboxMessageHandler của phân hệ) cho mọi sự kiện Pending cùng loại,
    /// rồi đánh dấu Done. Trả số sự kiện đã xử lý.
    /// </summary>
    public async Task<int> RunOutboxAsync(string eventType)
    {
        var events = await Sys(db => db.OutboxEvents.Where(e => e.State == "Pending" && e.Payload.Contains($"\"{eventType}\"")).ToListAsync());
        foreach (var e in events)
        {
            var message = new Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent(e.Id, e.CompanyId, e.SourceType, e.SourceId, e.Payload,
                e.CreatedAt, e.CreatedByUserId);
            if (message.EventType != eventType) continue;
            await WithScope(async sp =>
            {
                var handler = sp.GetServices<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler>().Single(h => h.EventType == eventType);
                return await handler.HandleAsync(message, CancellationToken.None);
            });
            await Sys(async db =>
            {
                var row = await db.OutboxEvents.SingleAsync(x => x.Id == e.Id);
                db.Entry(row).Property(x => x.State).CurrentValue = "Done";
                return await db.SaveChangesAsync();
            });
        }
        return events.Count;
    }

    /// <summary>Giả lập Worker: chuyển sự kiện "thư tới người liên hệ CRM đã được nhận" cho CRM (FR-CRM-006).</summary>
    public async Task<int> RunContactEmailOutboxAsync()
    {
        var events = await Sys(db => db.OutboxEvents.Where(e => e.State == "Pending" && e.Payload.Contains("\"EmailContactMessageAccepted\""))
            .ToListAsync());
        foreach (var e in events)
        {
            var message = new Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent(e.Id, e.CompanyId, e.SourceType, e.SourceId, e.Payload,
                e.CreatedAt, e.CreatedByUserId);
            await WithScope(sp => new Ems.Modules.Communication.Infrastructure.Sending.EmailContactMessageAcceptedHandler(
                sp.GetServices<Ems.Modules.Communication.Contracts.IContactEmailListener>()).HandleAsync(message, CancellationToken.None));
            await Sys(async db =>
            {
                var row = await db.OutboxEvents.SingleAsync(x => x.Id == e.Id);
                db.Entry(row).Property(x => x.State).CurrentValue = "Done";
                return await db.SaveChangesAsync();
            });
        }
        return events.Count;
    }

    /// <summary>Giả lập Worker cho một bộ xử lý Outbox bất kỳ: chạy mọi việc Pending đúng loại sự kiện của bộ xử lý, ghi kết quả. Trả số việc.</summary>
    public async Task<int> RunOutboxAsync<THandler>() where THandler : class, Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler
    {
        var type = await WithScope(sp => Task.FromResult(ActivatorUtilities.CreateInstance<THandler>(sp).EventType));
        var events = await Sys(db => db.OutboxEvents.Where(e => e.State == "Pending" && e.Payload.Contains("\"eventType\":\"" + type + "\"")).ToListAsync());
        foreach (var e in events)
        {
            var message = new Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent(e.Id, e.CompanyId, e.SourceType, e.SourceId, e.Payload,
                e.CreatedAt, e.CreatedByUserId);
            var result = await WithScope(sp => ActivatorUtilities.CreateInstance<THandler>(sp).HandleAsync(message, CancellationToken.None));
            await Sys(async db =>
            {
                var row = await db.OutboxEvents.SingleAsync(x => x.Id == e.Id);
                db.Entry(row).Property(x => x.State).CurrentValue = result.ToString();
                return await db.SaveChangesAsync();
            });
        }
        return events.Count;
    }

    /// <summary>Giả lập Worker: chuyển sự kiện "người dùng Zalo chia sẻ thông tin" cho CRM (tự gắn người liên hệ trùng số – 2026-11-23).</summary>
    public async Task<int> RunZaloUserInfoOutboxAsync()
    {
        var events = await Sys(db => db.OutboxEvents.Where(e => e.State == "Pending" && e.Payload.Contains("\"ZaloUserInfoSharedEvent\"")).ToListAsync());
        foreach (var e in events)
        {
            var message = new Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent(e.Id, e.CompanyId, e.SourceType, e.SourceId, e.Payload,
                e.CreatedAt, e.CreatedByUserId);
            await WithScope(sp => new Ems.Modules.Communication.Infrastructure.Sending.ZaloUserInfoSharedHandler(
                sp.GetServices<Ems.Modules.Communication.Contracts.IZaloUserInfoListener>()).HandleAsync(message, CancellationToken.None));
            await Sys(async db =>
            {
                var row = await db.OutboxEvents.SingleAsync(x => x.Id == e.Id);
                db.Entry(row).Property(x => x.State).CurrentValue = "Done";
                return await db.SaveChangesAsync();
            });
        }
        return events.Count;
    }

    public Task<T> Eml<T>(Func<CommunicationDbContext, Task<T>> action) =>
        WithScope(sp => action(sp.GetRequiredService<CommunicationDbContext>()));

    /// <summary>Dịch vụ email giả: ghi thư đã gửi, trả kết quả lần lượt theo <see cref="FakeEmailSender.Results"/>.</summary>
    public FakeEmailSender Email { get; } = new();

    /// <summary>Cấu hình Outbox mà <see cref="RunEmailOutboxAsync"/> giả lập (cửa sổ thử lại – A7).</summary>
    public Ems.BuildingBlocks.Infrastructure.Outbox.OutboxOptions OutboxSettings { get; } = new();

    /// <summary>
    /// Giả lập Worker gửi thư: chạy bộ gửi thật (EmailDispatcher) cho mọi việc EmailMessageQueued đã tới hạn đang Pending/Retry;
    /// cập nhật trạng thái Outbox như OutboxProcessor (Retry → đặt lại hạn = bây giờ để lần chạy sau nhận tiếp).
    /// </summary>
    public async Task<int> RunEmailOutboxAsync()
    {
        var now = Clock.GetUtcNow();
        var events = await Sys(db => db.OutboxEvents.Where(e => (e.State == "Pending" || e.State == "Retry") && e.NextAttemptAt <= now
                                                                && e.Payload.Contains("\"EmailMessageQueued\"")).ToListAsync());
        foreach (var e in events)
        {
            var message = new Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent(e.Id, e.CompanyId, e.SourceType, e.SourceId, e.Payload,
                e.CreatedAt, e.CreatedByUserId);
            var outcome = await WithScope(async sp =>
            {
                var handler = new Ems.Modules.Communication.Infrastructure.Sending.EmailMessageQueuedHandler(
                    sp.GetRequiredService<Ems.Modules.Communication.Application.Sending.EmailDispatcher>());
                var result = await handler.HandleAsync(message, CancellationToken.None);
                // Như OutboxProcessor (A7): hết cửa sổ thử lại tính từ giờ hẹn → Failed và báo bộ xử lý đưa thư về trạng thái cuối.
                if (result == Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Retry
                    && Ems.BuildingBlocks.Infrastructure.Outbox.OutboxRetryWindow.IsExhausted(message, now, OutboxSettings))
                {
                    await handler.OnRetryExhaustedAsync(message, CancellationToken.None);
                    result = Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Failed;
                }
                return result;
            });
            await Sys(async db =>
            {
                var row = await db.OutboxEvents.SingleAsync(x => x.Id == e.Id);
                db.Entry(row).Property(x => x.State).CurrentValue = outcome switch
                {
                    Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Done => "Done",
                    Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Retry => "Retry",
                    Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Failed => "Failed",
                    _ => "Needs_Reconciliation",
                };
                return await db.SaveChangesAsync();
            });
        }
        return events.Count;
    }

    /// <summary>
    /// Áp kết quả "đã duyệt" cho hồ sơ như Worker làm khi quy trình SYS Approved (dùng bộ IWorkflowResourceProvider và
    /// IWorkflowOutcomeHandler thật của phân hệ) – để test nghiệp vụ không phải dựng cả quy trình duyệt.
    /// </summary>
    public Task ApproveAsync(string resourceType, Guid resourceId) => WithScope(async sp =>
    {
        var provider = sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>().Single(p => p.ResourceType == resourceType);
        var snapshot = await provider.GetSnapshotAsync(resourceId);
        if (snapshot.IsFailure) throw new InvalidOperationException($"Không trình được {resourceType}: {snapshot.Error.Code}");
        var handler = sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowOutcomeHandler>().Single(h => h.ResourceType == resourceType);
        await handler.ApplyAsync(new Ems.BuildingBlocks.Application.Workflow.WorkflowCompletion(
            Guid.NewGuid(), resourceType, resourceId, snapshot.Value.Version, Ems.BuildingBlocks.Application.Workflow.WorkflowOutcome.Approved));
        return 0;
    });

    /// <summary>
    /// Giả lập Worker: chuyển mọi sự kiện WorkflowInstanceCompleted chưa xử lý cho phân hệ sở hữu hồ sơ (qua dispatcher thật).
    /// </summary>
    public async Task<int> RunWorkflowOutboxAsync()
    {
        var events = await Sys(db => db.OutboxEvents.Where(e => e.State == "Pending" && e.Payload.Contains("\"WorkflowInstanceCompleted\""))
            .ToListAsync());
        foreach (var e in events)
        {
            var message = new Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent(
                e.Id, e.CompanyId, e.SourceType, e.SourceId, e.Payload, e.CreatedAt, e.CreatedByUserId);
            var completed = message.ReadData<Ems.Modules.Platform.Domain.WorkflowInstanceCompleted>()!;
            await WithScope(async sp =>
            {
                await sp.GetRequiredService<WorkflowOutcomeDispatcher>().DispatchAsync(message.SourceId, completed, CancellationToken.None);
                return 0;
            });
        }
        await Sys(async db =>
        {
            foreach (var e in await db.OutboxEvents.Where(x => events.Select(v => v.Id).Contains(x.Id)).ToListAsync())
                db.Entry(e).Property(x => x.State).CurrentValue = "Done";
            return await db.SaveChangesAsync();
        });
        return events.Count;
    }

    public void Dispose()
    {
        _provider.Dispose();
        if (!Directory.Exists(FileRoot)) return;
        // Kho chỉ ghi thêm đặt thuộc tính chỉ đọc cho tệp; gỡ trước khi dọn thư mục tạm.
        foreach (var file in Directory.EnumerateFiles(FileRoot, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(FileRoot, recursive: true);
    }
}

/// <summary>Băm giả cho kiểm thử đơn vị (KT-01) – chỉ cần phân biệt được mật khẩu; PBKDF2 thật chạy trong Ems.IntegrationTests.</summary>
internal sealed class TestPasswordHasher : Ems.Modules.Security.Application.Credentials.IPasswordHasher
{
    public string Hash(string password) => "test-hash:" + password;

    public bool Verify(string hash, string password) => hash == Hash(password);
}

/// <summary>Bộ phân tích khuôn mặt "chưa cài mô hình" cho kiểm thử đơn vị (chức năng chấm công khuôn mặt mặc định tắt).</summary>
internal sealed class NoFaceAnalyzer : Ems.Modules.TimeAttendance.Application.MobilePunches.IFaceAnalyzer
{
    public bool Available => false;

    public Ems.Modules.TimeAttendance.Domain.FaceImageResult Analyze(byte[] image) =>
        Ems.Modules.TimeAttendance.Domain.FaceImageResult.Fail(Ems.Modules.TimeAttendance.Domain.FaceImageStatus.Unreadable);
}
