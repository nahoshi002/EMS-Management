using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Asset.Application.Assets;

// API-AST-05 · trình hồ sơ thiết bị (Draft → Active) và FR-AST-006 trình thanh lý (Active → Disposed) qua SYS Workflow.
// Phiên bản hồ sơ = Row_Version + thời điểm sửa cuối của Equipment (BR-WF-01).

/// <summary>API-AST-05: trình phát hành hồ sơ thiết bị nháp.</summary>
[RequirePermission(AssetPermissions.Equipment.Submit)]
public sealed record SubmitEquipmentCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>FR-AST-006: trình duyệt thanh lý thiết bị đang dùng.</summary>
[RequirePermission(AssetPermissions.Equipment.Dispose)]
public sealed record SubmitEquipmentDisposalCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

internal sealed class EquipmentSubmitHandlers(AssetAccess access, IWorkflowModuleApi workflow) :
    ICommandHandler<SubmitEquipmentCommand, WorkflowInstanceDto>,
    ICommandHandler<SubmitEquipmentDisposalCommand, WorkflowInstanceDto>
{
    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitEquipmentCommand command, CancellationToken cancellationToken) =>
        await access.CanSeeAsync(AssetPermissions.Equipment.Submit, command.Id, cancellationToken)
            ? await workflow.SubmitAsync(EquipmentWorkflowResource.Type, command.Id, cancellationToken)
            : CommonErrors.NotFound(nameof(Equipment));

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitEquipmentDisposalCommand command, CancellationToken cancellationToken) =>
        await access.CanSeeAsync(AssetPermissions.Equipment.Dispose, command.Id, cancellationToken)
            ? await workflow.SubmitAsync(EquipmentDisposalWorkflowResource.Type, command.Id, cancellationToken)
            : CommonErrors.NotFound(nameof(Equipment));
}

internal static class EquipmentVersion
{
    public static string Of(Equipment e) => $"{Convert.ToBase64String(e.RowVersion)}|{(e.UpdatedAt ?? e.CreatedAt).UtcTicks}";
}

/// <summary>Thiết bị là hồ sơ nguồn của quy trình phát hành (Resource_Type = "Equipment"): trình được khi còn nháp.</summary>
internal sealed class EquipmentWorkflowResource(IAssetDbContext db) : IWorkflowResourceProvider
{
    public const string Type = nameof(Equipment);

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var equipment = await db.Equipment.AsNoTracking().FirstOrDefaultAsync(e => e.Id == resourceId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        if (!equipment.IsDraft) return AssetErrors.EquipmentNotDraft;
        return new WorkflowResourceSnapshot(EquipmentVersion.Of(equipment), equipment.CreatedByUserId, Amount: null);
    }
}

/// <summary>
/// Thanh lý (Resource_Type = "Equipment_Disposal", Resource_ID = Equipment_ID): sổ 06 chưa có bảng phương án thanh lý nên hồ sơ
/// nguồn là chính thiết bị. Trình được khi thiết bị Active, không còn bàn giao chưa kết thúc và không còn lịch sử dụng giữ chỗ.
/// </summary>
internal sealed class EquipmentDisposalWorkflowResource(IAssetDbContext db, TimeProvider clock) : IWorkflowResourceProvider
{
    public const string Type = "Equipment_Disposal";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var equipment = await db.Equipment.AsNoTracking().FirstOrDefaultAsync(e => e.Id == resourceId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        if (!equipment.IsActive) return AssetErrors.EquipmentNotActive;
        if (await DisposalRules.BlockedAsync(db, resourceId, clock.GetUtcNow(), cancellationToken)) return AssetErrors.DisposalBlockedByAssignment;
        // Người lập phương án thanh lý chính là người trình (không phải người tạo hồ sơ thiết bị): SYS đã chặn người trình tự duyệt
        // cuối qua người tạo quy trình (FR-SYS-004). Không trả người gọi hiện tại – SYS gọi lại hàm này lúc người duyệt quyết định.
        return new WorkflowResourceSnapshot(EquipmentVersion.Of(equipment), PreparedByUserId: null, Amount: null);
    }
}

internal static class DisposalRules
{
    public static async Task<bool> BlockedAsync(IAssetDbContext db, Guid equipmentId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.EquipmentAssignments.AnyAsync(a => a.EquipmentId == equipmentId
                                                    && (a.Status == EquipmentAssignmentStatus.Pending_Acceptance
                                                        || (a.Status == EquipmentAssignmentStatus.Active && (a.EndAt == null || a.EndAt > now))),
            cancellationToken)
        || await db.EquipmentBookings.AnyAsync(b => b.EquipmentId == equipmentId
                                                    && (b.Status == EquipmentBookingStatus.Booked || b.Status == EquipmentBookingStatus.In_Use),
            cancellationToken);
}

/// <summary>Worker: Approved → áp kết quả nếu thiết bị vẫn đúng phiên bản đã duyệt (BR-WF-01). Idempotent.</summary>
internal sealed class EquipmentWorkflowOutcome(IAssetDbContext db, ILogger<EquipmentWorkflowOutcome> logger) : IWorkflowOutcomeHandler
{
    public string ResourceType => EquipmentWorkflowResource.Type;

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;
        var equipment = await db.Equipment.FirstOrDefaultAsync(e => e.Id == completion.ResourceId, cancellationToken);
        if (equipment is null || !equipment.IsDraft) return;
        if (EquipmentVersion.Of(equipment) != completion.ResourceVersion)
        {
            logger.LogWarning("Thiết bị {EquipmentId} đã đổi sau khi duyệt (quy trình {InstanceId}); cần trình lại.", equipment.Id, completion.InstanceId);
            return;
        }

        equipment.Activate();
        await db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class EquipmentDisposalWorkflowOutcome(IAssetDbContext db, TimeProvider clock, ILogger<EquipmentDisposalWorkflowOutcome> logger)
    : IWorkflowOutcomeHandler
{
    public string ResourceType => EquipmentDisposalWorkflowResource.Type;

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return;
        var equipment = await db.Equipment.FirstOrDefaultAsync(e => e.Id == completion.ResourceId, cancellationToken);
        if (equipment is null || !equipment.IsActive) return;
        if (EquipmentVersion.Of(equipment) != completion.ResourceVersion
            || await DisposalRules.BlockedAsync(db, equipment.Id, clock.GetUtcNow(), cancellationToken))
        {
            logger.LogWarning("Thiết bị {EquipmentId} đã đổi hoặc phát sinh bàn giao/lịch sau khi duyệt thanh lý (quy trình {InstanceId}); cần trình lại.",
                equipment.Id, completion.InstanceId);
            return;
        }

        equipment.MarkDisposed();
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Thiết bị làm nguồn liên kết đa loại (DOC Document_Link, SYS Workflow_Instance): theo AST.Equipment.Read và phạm vi.</summary>
internal sealed class EquipmentResourceAccess(IAssetDbContext db, IPermissionService permissions, AssetAccess access) : IResourceAccessProvider
{
    public string ResourceType => EquipmentWorkflowResource.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.Equipment.AnyAsync(e => e.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(AssetPermissions.Equipment.Read, cancellationToken)
        && await access.CanSeeAsync(AssetPermissions.Equipment.Read, resourceId, cancellationToken);
}

/// <summary>Quy trình thanh lý (Resource_Type "Equipment_Disposal") trỏ tới chính thiết bị.</summary>
internal sealed class EquipmentDisposalResourceAccess(EquipmentResourceAccess equipment) : IResourceAccessProvider
{
    public string ResourceType => EquipmentDisposalWorkflowResource.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => equipment.ExistsAsync(resourceId, cancellationToken);

    public Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) => equipment.CanReadAsync(resourceId, cancellationToken);
}
