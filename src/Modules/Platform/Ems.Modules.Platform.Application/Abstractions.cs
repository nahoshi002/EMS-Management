using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Platform.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application;

public interface IPlatformDbContext : IUnitOfWork
{
    DbSet<WorkflowDefinition> WorkflowDefinitions { get; }
    DbSet<WorkflowVersion> WorkflowVersions { get; }
    DbSet<WorkflowInstance> WorkflowInstances { get; }
    DbSet<WorkflowTask> WorkflowTasks { get; }
    DbSet<ImportBatch> ImportBatches { get; }
    DbSet<IntegrationMessage> IntegrationMessages { get; }
}

/// <summary>
/// Mã quyền SYS. Ma trận sổ 06: ADMIN "Xem tạo sửa trình", không duyệt; APP duyệt "theo quy trình và hạn mức"
/// trên "hồ sơ bước được giao"; EMP "Xem; gửi yêu cầu khi phù hợp – bản thân hoặc được giao".
/// </summary>
public static class PlatformPermissions
{
    public static class Definition
    {
        public const string Read = "SYS.WorkflowDefinition.Read";
        public const string Manage = "SYS.WorkflowDefinition.Manage";
    }

    public static class Instance
    {
        public const string Read = "SYS.WorkflowInstance.Read";
        public const string Create = "SYS.WorkflowInstance.Create";
        public const string Cancel = "SYS.WorkflowInstance.Cancel";

        /// <summary>Xác định lại người duyệt cho quy trình đang giữ chờ (FR-SYS-004).</summary>
        public const string Manage = "SYS.WorkflowInstance.Manage";

        /// <summary>API-SYS-06 báo cáo quy trình (FR-SYS-008) – số liệu theo phạm vi SYS.WorkflowInstance.Read.</summary>
        public const string Report = "SYS.WorkflowInstance.Report";
    }

    public static class Task
    {
        /// <summary>Xem hàng đợi và quyết định bước được giao (hoặc được ủy quyền).</summary>
        public const string Decide = "SYS.WorkflowTask.Decide";
    }

    /// <summary>FR-SYS-006. Ngoài quyền này, người nhập cần quyền nghiệp vụ của loại lô (vd HR.Employee.Create).</summary>
    public static class Import
    {
        public const string Read = "SYS.ImportBatch.Read";
        public const string Create = "SYS.ImportBatch.Create";
    }

    /// <summary>BR-INT-01, NFR-INT-001. Receive chỉ cấp cho tài khoản dịch vụ của hệ thống ngoài.</summary>
    public static class Integration
    {
        public const string Read = "SYS.IntegrationMessage.Read";
        public const string Receive = "SYS.IntegrationMessage.Receive";
        public const string Reconcile = "SYS.IntegrationMessage.Reconcile";
    }
}

internal sealed class PlatformPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        new[]
        {
            PlatformPermissions.Definition.Read, PlatformPermissions.Definition.Manage,
            PlatformPermissions.Instance.Read, PlatformPermissions.Instance.Create, PlatformPermissions.Instance.Cancel,
            PlatformPermissions.Instance.Manage, PlatformPermissions.Instance.Report,
            PlatformPermissions.Task.Decide,
            PlatformPermissions.Import.Read, PlatformPermissions.Import.Create,
            PlatformPermissions.Integration.Read, PlatformPermissions.Integration.Receive, PlatformPermissions.Integration.Reconcile,
        }.Select(code => PermissionDefinition.FromCode(code));
}
