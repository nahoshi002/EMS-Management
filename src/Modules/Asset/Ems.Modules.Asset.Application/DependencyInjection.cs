using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Asset.Application.Certificates;
using Ems.Modules.Asset.Application.Eligibility;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Asset.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAssetApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, AssetDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<AssetAccess>();
        services.AddScoped<Ems.Modules.Asset.Contracts.IAssetModuleApi, AssetModuleApi>();
        services.AddScoped<EligibilityService>();
        services.AddScoped<CertificateReminderService>();
        services.AddScoped<BookingHolderNotifier>();          // C10
        services.AddScoped<EquipmentFromReceiptService>();    // C8
        services.AddScoped<RecertificationNotifier>();        // C11
        services.AddOptions<CertificateReminderOptions>();

        // Hồ sơ nguồn của SYS Workflow: phát hành thiết bị, thanh lý (FR-AST-006), phê duyệt giấy (FR-EQC-006).
        services.AddScoped<IWorkflowResourceProvider, EquipmentWorkflowResource>();
        services.AddScoped<IWorkflowOutcomeHandler, EquipmentWorkflowOutcome>();
        services.AddScoped<IWorkflowResourceProvider, EquipmentDisposalWorkflowResource>();
        services.AddScoped<IWorkflowOutcomeHandler, EquipmentDisposalWorkflowOutcome>();
        services.AddScoped<IWorkflowResourceProvider, CertificateWorkflowResource>();
        services.AddScoped<IWorkflowOutcomeHandler, CertificateWorkflowOutcome>();

        // Liên kết đa loại (DOC Document_Link, SYS Workflow_Instance).
        services.AddScoped<EquipmentResourceAccess>();
        services.AddScoped<IResourceAccessProvider>(sp => sp.GetRequiredService<EquipmentResourceAccess>());
        services.AddScoped<IResourceAccessProvider, EquipmentDisposalResourceAccess>();
        services.AddScoped<IResourceAccessProvider, CertificateResourceAccess>();

        services.AddScoped<IExportHandler, EquipmentExportHandler>();
        services.AddScoped<IExportHandler, CertificateExportHandler>();
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        static bool Flag(ExportFilters f, string name) => string.Equals(f.Text(name), "true", StringComparison.OrdinalIgnoreCase);

        // Tên hiển thị "Mã – Tên" cho cột tham chiếu của các tệp xuất (mọi phân hệ).
        services.AddExportNameLookup<IAssetDbContext>(RefKinds.Equipment, async (db, ids, ct) =>
            (await db.Equipment.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.Code, e.Name }).ToListAsync(ct))
            .ToDictionary(e => e.Id, e => $"{e.Code} – {e.Name}"));
        services.AddExportNameLookup<IAssetDbContext>(RefKinds.EquipmentType, async (db, ids, ct) =>
            (await db.EquipmentTypes.AsNoTracking().Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.Code, t.Name }).ToListAsync(ct))
            .ToDictionary(t => t.Id, t => $"{t.Code} – {t.Name}"));

        services.AddListExport<EquipmentTypeDto>("Equipment_Type", AssetPermissions.EquipmentType.Read, ["Search", "Status"],
            (f, page) =>
            {
                var status = f.Enum<EquipmentTypePolicyStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListEquipmentTypesQuery(page, f.Text("Search"), status.Value));
            },
            ListExports.Col<EquipmentTypeDto>("Mã", r => r.Code),
            ListExports.Col<EquipmentTypeDto>("Tên", r => r.Name),
            ListExports.Col<EquipmentTypeDto>("Trạng thái", r => StatusLabels.Of(r.PolicyStatus)));

        services.AddListExport<MaintenanceRequestListItemDto>("Maintenance_Request", AssetPermissions.Equipment.Read,
            ["Search", "Status", "Type", "Open_Only", "Overdue"],
            (f, page) =>
            {
                var status = f.Enum<MaintenanceRequestStatus>("Status");
                if (status.IsFailure) return status.Error;
                var type = f.Enum<MaintenanceRequestType>("Type");
                if (type.IsFailure) return type.Error;
                return ListExports.Paged(new ListAllMaintenanceRequestsQuery(page, f.Text("Search"), status.Value, type.Value, Flag(f, "Open_Only"),
                    Flag(f, "Overdue")));
            },
            ListExports.Col<MaintenanceRequestListItemDto>("Thiết bị", r => $"{r.EquipmentCode} – {r.EquipmentName}"),
            ListExports.Col<MaintenanceRequestListItemDto>("Loại yêu cầu", r => r.Request.Type switch
            {
                "Preventive" => "Bảo trì phòng ngừa",
                "Breakdown" => "Báo hỏng",
                "Recertification" => "Xử lý giấy kiểm định/hiệu chuẩn",
                _ => r.Request.Type,
            }),
            ListExports.Col<MaintenanceRequestListItemDto>("Hạn", r => r.Request.DueDate, CellKind.Date),
            ListExports.Col<MaintenanceRequestListItemDto>("Quá hạn", r => r.Overdue),
            ListExports.Col<MaintenanceRequestListItemDto>("Trạng thái", r => StatusLabels.Of(r.Request.Status)),
            ListExports.Col<MaintenanceRequestListItemDto>("Kết quả", r => r.Request.Result),
            ListExports.Col<MaintenanceRequestListItemDto>("Chi phí", r => r.Request.Cost, CellKind.Number),
            ListExports.Col<MaintenanceRequestListItemDto>("Tạo lúc", r => r.Request.CreatedAt, CellKind.DateTime));

        // Danh sách không phân trang; "Áp dụng cho" = thiết bị hoặc nhóm thiết bị (tách hai cột, tên tra qua bộ tra tên).
        services.AddArrayExport<EquipmentRequirementDto>("Equipment_Requirement", CertificatePermissions.RequirementRead,
            ["Equipment_Type_ID", "Equipment_ID", "Kind", "Effective_On"],
            f =>
            {
                var type = f.Guid("Equipment_Type_ID");
                if (type.IsFailure) return type.Error;
                var equipment = f.Guid("Equipment_ID");
                if (equipment.IsFailure) return equipment.Error;
                var kind = f.Enum<EquipmentRequirementKind>("Kind");
                if (kind.IsFailure) return kind.Error;
                var on = f.Date("Effective_On");
                if (on.IsFailure) return on.Error;
                return ListExports.Array(new ListEquipmentRequirementsQuery(type.Value, equipment.Value, kind.Value, on.Value));
            },
            ListExports.Ref<EquipmentRequirementDto>("Áp dụng cho: Thiết bị", r => r.EquipmentId, RefKinds.Equipment),
            ListExports.Ref<EquipmentRequirementDto>("Áp dụng cho: Nhóm thiết bị", r => r.EquipmentId is null ? r.EquipmentTypeId : null, RefKinds.EquipmentType),
            ListExports.Col<EquipmentRequirementDto>("Loại giấy", r => r.Kind switch
            {
                "Inspection" => "Kiểm định",
                "Calibration" => "Hiệu chuẩn",
                _ => r.Kind,
            }),
            ListExports.Col<EquipmentRequirementDto>("Phiên bản", r => r.VersionNumber, CellKind.Number),
            ListExports.Col<EquipmentRequirementDto>("Phạm vi yêu cầu", r => r.Scope),
            ListExports.Col<EquipmentRequirementDto>("Bắt buộc có giấy", r => r.IsRequired ? "Bắt buộc có giấy" : "Miễn"),
            ListExports.Col<EquipmentRequirementDto>("Giấy phải có thời hạn", r => r.ExpiryRequired),
            ListExports.Col<EquipmentRequirementDto>("Hiệu lực từ", r => r.EffectiveFrom, CellKind.Date),
            ListExports.Col<EquipmentRequirementDto>("Hiệu lực đến", r => r.EffectiveTo, CellKind.Date),
            ListExports.Col<EquipmentRequirementDto>("Căn cứ", r => r.Basis));
    }
}
