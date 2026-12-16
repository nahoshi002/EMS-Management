using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Platform.Application;

/// <summary>Phân hệ sở hữu hồ sơ trình duyệt qua đây (vd API-DOC-05); quyền "trình" do phân hệ đó kiểm tra.</summary>
internal sealed class WorkflowModuleApi(IPlatformDbContext db, WorkflowSubmission submission, Policies.WorkflowPolicyResolver policies,
    Ems.BuildingBlocks.Application.Persistence.IModuleTransaction transaction) : IWorkflowModuleApi
{
    public Task<WorkflowPolicyInfo> GetPolicyAsync(string resourceType, CancellationToken cancellationToken = default) =>
        policies.GetAsync(resourceType, cancellationToken);

    public Task<Result<WorkflowInstanceDto>> SubmitAsync(string resourceType, Guid resourceId, CancellationToken cancellationToken = default) =>
        SubmitAsync(resourceType, resourceId, null, cancellationToken);

    public async Task<Result<WorkflowInstanceDto>> SubmitAsync(string resourceType, Guid resourceId, bool? approvalOverride,
        CancellationToken cancellationToken = default)
    {
        // B2 (rà soát 2026-12-11): phân hệ nguồn đang mở giao dịch chung → ghi quy trình trong cùng giao dịch với hồ sơ (SQ00).
        await transaction.EnlistAsync(db, cancellationToken);
        var created = await submission.CreateDraftAsync(resourceType, resourceId, cancellationToken);
        if (created.IsFailure) return created.Error;

        var submitted = await submission.SubmitAsync(created.Value, cancellationToken, approvalOverride);
        if (submitted.IsFailure) return submitted.Error;
        await db.SaveChangesAsync(cancellationToken);
        return created.Value.ToDto();
    }

    public async Task<IReadOnlySet<Guid>> GetPendingResourceIdsAsync(string resourceType, IReadOnlyCollection<Guid>? resourceIds,
        CancellationToken cancellationToken = default)
    {
        if (resourceIds is { Count: 0 }) return new HashSet<Guid>();
        var query = db.WorkflowInstances.AsNoTracking().Where(i => i.ResourceType == resourceType
            && (i.Status == WorkflowInstanceStatus.Submitted || i.Status == WorkflowInstanceStatus.In_Review));
        if (resourceIds is not null) query = query.Where(i => resourceIds.Contains(i.ResourceId));
        return (await query.Select(i => i.ResourceId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
    }
}

/// <summary>
/// Chuyển kết quả quy trình (sự kiện <see cref="WorkflowInstanceCompleted"/>) cho phân hệ sở hữu hồ sơ.
/// Gọi từ bộ xử lý Outbox trong Worker; loại hồ sơ chưa có bộ áp kết quả thì bỏ qua.
/// </summary>
public sealed class WorkflowOutcomeDispatcher(IEnumerable<IWorkflowOutcomeHandler> handlers, ILogger<WorkflowOutcomeDispatcher> logger)
{
    public async Task DispatchAsync(Guid instanceId, WorkflowInstanceCompleted completed, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<WorkflowOutcome>(completed.Outcome, out var outcome))
        {
            logger.LogError("Kết quả quy trình không hợp lệ {Outcome} ({InstanceId}).", completed.Outcome, instanceId);
            return;
        }

        var handler = handlers.FirstOrDefault(h => h.ResourceType == completed.ResourceType);
        if (handler is null)
        {
            logger.LogInformation("Không có bộ áp kết quả cho loại hồ sơ {ResourceType}; bỏ qua {InstanceId}.", completed.ResourceType, instanceId);
            return;
        }

        await handler.ApplyAsync(new WorkflowCompletion(instanceId, completed.ResourceType, completed.ResourceId,
            completed.ResourceVersion, outcome), cancellationToken);
    }
}

/// <summary>
/// Quy trình (Workflow_Definition) làm nguồn liên kết đa loại – RSK gắn rủi ro với quy trình (FR-RSK-001). Xem theo quyền SYS.WorkflowDefinition.Read.
/// </summary>
internal sealed class WorkflowDefinitionResourceAccess(IPlatformDbContext db, Ems.BuildingBlocks.Application.Security.IPermissionService permissions)
    : Ems.BuildingBlocks.Application.Security.IResourceAccessProvider
{
    public const string Type = "Workflow_Definition";

    public string ResourceType => Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(db.WorkflowDefinitions, d => d.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(PlatformPermissions.Definition.Read, cancellationToken) && await ExistsAsync(resourceId, cancellationToken);
}

public static class DependencyInjection
{
    public static IServiceCollection AddPlatformApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, PlatformDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<WorkflowSubmission>();
        services.AddScoped<Instances.InstanceAccess>();
        services.AddScoped<Override.OverrideAccess>();
        services.AddScoped<Policies.WorkflowPolicyResolver>();
        services.AddScoped<IWorkflowModuleApi, WorkflowModuleApi>();
        services.AddScoped<WorkflowOutcomeDispatcher>();
        services.AddScoped<Ems.BuildingBlocks.Application.Security.IResourceAccessProvider, WorkflowDefinitionResourceAccess>();
        services.AddScoped<Imports.ImportFileReader>();
        services.AddScoped<Imports.ImportAccess>();
        services.AddOptions<Imports.ImportOptions>();
        services.AddOptions<Exports.ExportOptions>();
        services.AddScoped<IIntegrationLedger, Integration.IntegrationLedger>();
        // Ký số VNPT SmartCA (2026-11-28).
        services.AddOptions<Signing.SmartCaOptions>();
        services.AddScoped<IDigitalSigningService, Signing.DigitalSigningService>();
        services.AddScoped<Signing.ISignerIdentity, Signing.SignerIdentity>();
        services.AddSingleton<Settings.IHostAddressResolver, Settings.DnsHostAddressResolver>();
        // Trợ lý AI (2026-12-10): cấu hình + 3 công cụ chỉ đọc.
        services.AddScoped<Assistant.AssistantConfig>();
        services.AddScoped<Assistant.IAssistantTool, Assistant.SearchUserGuideTool>();
        services.AddScoped<Assistant.IAssistantTool, Assistant.MyOverviewTool>();
        services.AddScoped<Assistant.IAssistantTool, Assistant.MyPendingApprovalsTool>();
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// Người trình đổi sang tên qua bộ tra tên User (IAM).
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        services.AddArrayExport<WorkflowDefinitionDto>("Workflow_Definition", PlatformPermissions.Definition.Read, ["Resource_Type"],
            f => ListExports.Array(new Definitions.ListWorkflowDefinitionsQuery(f.Text("Resource_Type"))),
            ListExports.Col<WorkflowDefinitionDto>("Mã", r => r.Code),
            ListExports.Col<WorkflowDefinitionDto>("Tên", r => r.Name),
            ListExports.Col<WorkflowDefinitionDto>("Loại hồ sơ", r => $"{r.ResourceType} ({ResourceTypeLabel(r.ResourceType)})"),
            ListExports.Col<WorkflowDefinitionDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<WorkflowInstanceListItemDto>("Workflow_Instance", PlatformPermissions.Instance.Read,
            ["Search", "Status", "Resource_Type", "Resource_ID", "Created_From", "Created_To"],
            (f, page) =>
            {
                var status = f.Enum<WorkflowInstanceStatus>("Status");
                if (status.IsFailure) return status.Error;
                var resource = f.Guid("Resource_ID");
                if (resource.IsFailure) return resource.Error;
                var from = f.Date("Created_From");
                if (from.IsFailure) return from.Error;
                var to = f.Date("Created_To");
                if (to.IsFailure) return to.Error;
                return ListExports.Paged(new Instances.ListWorkflowInstancesQuery(page, status.Value, f.Text("Resource_Type"), resource.Value,
                    from.Value, to.Value, f.Text("Search")));
            },
            ListExports.Col<WorkflowInstanceListItemDto>("Loại hồ sơ", r => ResourceTypeLabel(r.ResourceType)),
            ListExports.Col<WorkflowInstanceListItemDto>("ID hồ sơ", r => r.ResourceId),
            ListExports.Ref<WorkflowInstanceListItemDto>("Người trình", r => r.SubmittedByUserId, RefKinds.User),
            ListExports.Col<WorkflowInstanceListItemDto>("Trạng thái", r => StatusLabels.Of(r.Status)),
            ListExports.Col<WorkflowInstanceListItemDto>("Tạo lúc", r => r.CreatedAt, CellKind.DateTime));

        services.AddListExport<ImportBatchDto>("Import_Batch", PlatformPermissions.Import.Read, ["Search", "Type", "Status"],
            (f, page) =>
            {
                var status = f.Enum<ImportBatchStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new Imports.ListImportBatchesQuery(page, f.Text("Type"), status.Value, f.Text("Search")));
            },
            ListExports.Col<ImportBatchDto>("Loại nhập", r => r.Type),
            ListExports.Col<ImportBatchDto>("Tổng dòng", r => r.RowsTotal, CellKind.Number),
            ListExports.Col<ImportBatchDto>("Dòng đã ghi", r => r.RowsAccepted, CellKind.Number),
            ListExports.Col<ImportBatchDto>("Trạng thái", r => StatusLabels.Of(r.Status)),
            ListExports.Col<ImportBatchDto>("Lúc", r => r.CreatedAt, CellKind.DateTime));

        services.AddListExport<IntegrationMessageDto>("Integration_Message", PlatformPermissions.Integration.Read,
            ["Search", "Status", "System_Code", "Needs_Attention", "Direction", "External_Event_ID"],
            (f, page) =>
            {
                var status = f.Enum<IntegrationMessageStatus>("Status");
                if (status.IsFailure) return status.Error;
                var direction = f.Enum<IntegrationMessageDirection>("Direction");
                if (direction.IsFailure) return direction.Error;
                var needsAttention = bool.TryParse(f.Text("Needs_Attention"), out var b) && b;
                return ListExports.Paged(new Integration.ListIntegrationMessagesQuery(page, status.Value, f.Text("System_Code"), direction.Value,
                    f.Text("External_Event_ID"), f.Text("Search"), needsAttention));
            },
            ListExports.Col<IntegrationMessageDto>("Hệ thống", r => r.SystemCode),
            ListExports.Col<IntegrationMessageDto>("Mã sự kiện ngoài", r => r.ExternalEventId),
            ListExports.Col<IntegrationMessageDto>("Chiều", r => r.Direction switch { "Inbound" => "Nhận vào", "Outbound" => "Gửi ra", var d => d }),
            ListExports.Col<IntegrationMessageDto>("Số lần thử", r => r.RetryCount, CellKind.Number),
            ListExports.Col<IntegrationMessageDto>("Trạng thái", r => StatusLabels.Of(r.Status)),
            ListExports.Col<IntegrationMessageDto>("Lúc", r => r.CreatedAt, CellKind.DateTime));
    }

    // Cùng nhãn với vi.approval.resourceTypes trên web (WorkflowsPage resourceTypeLabel).
    private static readonly IReadOnlyDictionary<string, string> ResourceTypeLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Employee_Change_Request"] = "Đề nghị sửa thông tin",
        ["Department"] = "Đơn vị",
        ["Employee"] = "Nhân viên",
        ["Document"] = "Văn bản",
        ["Equipment"] = "Thiết bị",
        ["Equipment_Disposal"] = "Thanh lý thiết bị",
        ["Equipment_Certificate"] = "Giấy kiểm định",
        ["Employee_Contract"] = "Hợp đồng lao động",
        ["Employee_Decision"] = "Quyết định nhân sự",
        ["Employee_Evaluation"] = "Đánh giá nhân sự",
        ["Employee_Credential"] = "Bằng cấp",
        ["Training_Course"] = "Khóa học",
        ["Training_Enrollment"] = "Cử đi học",
        ["Email_Campaign"] = "Đợt gửi email",
        ["Attendance"] = "Công nhập tay",
        ["Attendance_Adjustment"] = "Giải trình công",
        ["Leave_Request"] = "Đơn nghỉ",
        ["Leave_Request_Cancellation"] = "Hủy đơn nghỉ",
        ["Payroll_Period"] = "Bảng lương",
        ["Payroll_Adjustment"] = "Điều chỉnh lương",
        ["Salary_Policy"] = "Chính sách lương",
        ["Budget"] = "Ngân sách",
        ["Finance_Request"] = "Đề nghị thu chi",
        ["Purchase_Request"] = "Nhu cầu mua",
        ["Purchase_Order"] = "Đơn mua",
        ["Supplier_Invoice"] = "Hóa đơn NCC",
        ["Stock_Count"] = "Kiểm kê kho",
        ["Project"] = "Dự án",
        ["Project_Baseline"] = "Kế hoạch dự án",
        ["Project_Milestone"] = "Nghiệm thu mốc",
        ["Risk_Review"] = "Quyết định rủi ro",
        ["Corrective_Action"] = "Hành động khắc phục",
        ["Customer"] = "Khách hàng",
        ["Case"] = "Hồ sơ khiếu nại",
        ["SLA_Policy"] = "Chính sách SLA",
        ["Care_Program"] = "Chương trình chăm sóc",
        ["Training_Commitment"] = "Cam kết đào tạo",
        ["Training_Repayment"] = "Hoàn trả chi phí đào tạo",
        ["Roster"] = "Bảng phân ca",
        ["Shift_Swap_Request"] = "Đổi ca / làm thay",
        ["Time_Clock_Device"] = "Máy chấm công",
        ["Portal_Case"] = "Hồ sơ từ cổng khách hàng",
        ["Workflow_Definition"] = "Quy trình duyệt",
    };

    internal static string ResourceTypeLabel(string type) => ResourceTypeLabels.TryGetValue(type, out var label) ? label : type;
}
