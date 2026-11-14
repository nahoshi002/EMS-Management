using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Asset.Application.Certificates;
using Ems.Modules.Asset.Application.Eligibility;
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
        return services;
    }
}
