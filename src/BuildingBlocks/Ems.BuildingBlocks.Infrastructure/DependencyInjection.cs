using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Infrastructure.Files;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ems.BuildingBlocks.Infrastructure;

/// <summary>Danh sách DbContext đã đăng ký, dùng để chạy migration lúc khởi động (chỉ CSDL Dev cục bộ).</summary>
public sealed record DbContextRegistration(Type ContextType);

public static class DependencyInjection
{
    public const string ConnectionStringName = "Ems";

    /// <summary>
    /// Đăng ký dịch vụ hạ tầng dùng chung. Host đăng ký ICurrentUser/ICorrelationContext riêng TRƯỚC lời gọi này
    /// (API dùng claim), nếu không sẽ dùng bản mặc định ẩn danh.
    /// </summary>
    public static IServiceCollection AddEmsInfrastructureCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        // Đa ngôn ngữ (ADR-0013): bản dịch gốc nhúng trong mã + bản sửa trên CSDL; một nguồn cho mỗi chuỗi kết nối, dùng chung cả tiến trình.
        var texts = Localization.EmsTextProvider.For(configuration.GetConnectionString("Ems"));
        Ems.SharedKernel.Localization.Texts.UseProvider(texts);
        services.TryAddSingleton(texts);
        services.TryAddSingleton<Application.Localization.ITranslationCatalog>(texts);
        services.TryAddScoped<ICurrentUser, AnonymousCurrentUser>();
        services.TryAddScoped<ICorrelationContext, DefaultCorrelationContext>();
        services.TryAddScoped<EmsDbContextServices>();

        services.AddEmsDbContext<SharedDbContext>(configuration, SharedDbContext.SchemaName);
        services.TryAddScoped<IAccessDeniedRecorder, AccessDeniedRecorder>();
        services.TryAddScoped<IRecordExistence, SqlRecordExistence>(); // LN-C17: 404 do ngoài phạm vi → ghi "Access_Denied"
        services.TryAddScoped<OutboxStore>();
        services.TryAddSingleton<Application.Persistence.ISerialNumberLock, Persistence.SqlServerSerialNumberLock>(); // số tự sinh không trùng khi đồng thời (NFR-PERF-001)
        services.TryAddSingleton<Application.Persistence.IExclusiveSection, Persistence.SqlServerExclusiveSection>(); // đoạn độc quyền không transaction (gọi hệ thống ngoài)
        // Một giao dịch cho nhiều phân hệ trong một yêu cầu (rà soát 2026-12-11 B2/B3): trình duyệt SYS, ghi chứng chỉ CER từ TRN.
        services.TryAddScoped<Application.Persistence.IModuleTransaction, Persistence.SqlServerModuleTransaction>();
        // Tệp Office (2026-11-23): xuất xlsx/pdf, nhập xlsx theo mẫu.
        services.AddOptions<Documents.PdfFontOptions>().Bind(configuration.GetSection(Documents.PdfFontOptions.SectionName));
        services.TryAddSingleton<Application.Exports.ITabularDocumentWriter, Documents.OfficeDocumentWriter>();
        services.TryAddSingleton<Application.Exports.ISpreadsheetReader, Documents.ClosedXmlSpreadsheetReader>();
        // Thể thức văn bản (NĐ 30/2020 – 2026-11-28): phần đầu, khối ký theo cấu hình "Reports".
        services.AddOptions<Application.Exports.ReportHeaderOptions>().Bind(configuration.GetSection(Application.Exports.ReportHeaderOptions.SectionName));
        services.TryAddScoped<Application.Exports.IReportHeaderBuilder, Documents.ReportHeaderBuilder>();
        // Module cấu hình (2026-11-23): mã hóa khóa bí mật, nạp lại sau khi lưu; IOptions<T> luôn đọc giá trị hiện hành (cấu hình sửa trên màn hình áp dụng ngay).
        services.TryAddSingleton<Settings.SettingsServices>();
        services.TryAddSingleton<Application.Settings.ISettingsSecrets>(sp => sp.GetRequiredService<Settings.SettingsServices>());
        services.TryAddSingleton<Application.Settings.ISettingsReloader>(sp => sp.GetRequiredService<Settings.SettingsServices>());
        services.AddOptions();
        services.Replace(ServiceDescriptor.Singleton(typeof(Microsoft.Extensions.Options.IOptions<>), typeof(Settings.LiveOptions<>)));
        // A8: thời gian xử lý một việc < thời gian lease – kiểm lúc khởi động (sai → không khởi động).
        services.AddOptions<OutboxOptions>().Bind(configuration.GetSection(OutboxOptions.SectionName)).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Microsoft.Extensions.Options.IValidateOptions<OutboxOptions>, OutboxOptionsValidator>());
        // Bộ nhớ tạm trong tiến trình (tối ưu 2026-11-29): trang tổng quan, quyền đã giải.
        services.AddMemoryCache();
        services.AddOptions<Application.Dashboard.DashboardOptions>().Bind(configuration.GetSection(Application.Dashboard.DashboardOptions.SectionName));

        // Kết nối ngân hàng (bước 7 – 2026-12-06): chọn bộ kết nối theo Banking:<mã>:Mode; bộ giả lập luôn có (bị chặn khi Production).
        services.TryAddScoped<Application.Banking.IBankGateway, Banking.BankGateway>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Application.Banking.IBankConnector, Banking.SimulatorBankConnector>());

        // ADR-0005: kho tệp sau IFileStore; Dev dùng thư mục cục bộ, production chọn khi chốt KT-04.
        services.AddOptions<LocalFileStoreOptions>().Bind(configuration.GetSection(LocalFileStoreOptions.SectionName));
        services.TryAddSingleton<IFileStore, LocalFileStore>();
        return services;
    }

    /// <summary>Đăng ký DbContext của phân hệ với SQL Server; bảng lịch sử migration nằm trong schema của phân hệ.</summary>
    public static IServiceCollection AddEmsDbContext<TContext>(this IServiceCollection services, IConfiguration configuration, string schema,
        string historyTable = "__EFMigrationsHistory")
        where TContext : DbContext
    {
        services.AddDbContext<TContext>(options => options.UseSqlServer(
            configuration.GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException(
                    $"Thiếu ConnectionStrings:{ConnectionStringName}. Dev: dotnet user-secrets set \"ConnectionStrings:{ConnectionStringName}\" \"...\"; " +
                    $"triển khai: biến môi trường ConnectionStrings__{ConnectionStringName}."),
            sql =>
            {
                // Hai context cùng schema (vd Shared và SYS ở Platform) cần bảng lịch sử riêng.
                sql.MigrationsHistoryTable(historyTable, schema);
                sql.EnableRetryOnFailure(3);
            }));
        services.AddSingleton(new DbContextRegistration(typeof(TContext)));
        return services;
    }
}
