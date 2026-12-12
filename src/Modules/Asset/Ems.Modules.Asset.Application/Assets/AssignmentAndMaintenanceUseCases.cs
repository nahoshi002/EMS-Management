using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Assets;

// ---- Bàn giao, điều chuyển, cho mượn: FR-AST-002, FR-AST-003, thiết kế NAH M05 ----

/// <summary>
/// Lịch sử bàn giao của thiết bị; <paramref name="At"/> = chỉ bàn giao người nhận đang giữ tại thời điểm đó
/// (FR-AST-002 "tra được người giữ thiết bị tại một thời điểm").
/// </summary>
[RequirePermission(AssetPermissions.Equipment.Read)]
public sealed record ListEquipmentAssignmentsQuery(Guid EquipmentId, DateTimeOffset? At) : IQuery<IReadOnlyList<EquipmentAssignmentDto>>;

/// <summary>Lập biên bản bàn giao (điều chuyển = thu hồi bàn giao cũ + bàn giao mới; cho mượn = có End_At dự kiến).</summary>
[RequirePermission(AssetPermissions.EquipmentAssignment.Manage)]
public sealed record CreateEquipmentAssignmentCommand(Guid EquipmentId, Guid? EmployeeId, Guid DepartmentId, DateTimeOffset StartAt, DateTimeOffset? EndAt)
    : ICommand<EquipmentAssignmentDto>;

/// <summary>FR-AST-002: người nhận xác nhận – chỉ cần đăng nhập, kiểm tra đúng người nhận trong handler.</summary>
[AllowAuthenticated]
public sealed record AcceptEquipmentAssignmentCommand(Guid AssignmentId, byte[] RowVersion) : ICommand<EquipmentAssignmentDto>;

[RequirePermission(AssetPermissions.EquipmentAssignment.Manage)]
public sealed record ReturnEquipmentAssignmentCommand(Guid AssignmentId, byte[] RowVersion, DateTimeOffset? EndAt) : ICommand<EquipmentAssignmentDto>;

[RequirePermission(AssetPermissions.EquipmentAssignment.Manage)]
public sealed record CancelEquipmentAssignmentCommand(Guid AssignmentId, byte[] RowVersion) : ICommand<EquipmentAssignmentDto>;

internal sealed class CreateEquipmentAssignmentValidator : AbstractValidator<CreateEquipmentAssignmentCommand>
{
    public CreateEquipmentAssignmentValidator()
    {
        RuleFor(x => x.EquipmentId).RequiredId();
        RuleFor(x => x.DepartmentId).RequiredId();
        RuleFor(x => x.EmployeeId).OptionalId();
        RuleFor(x => x.EndAt).GreaterThan(x => x.StartAt).When(x => x.EndAt.HasValue).WithMessage(_ => Texts.T("Thời điểm kết thúc phải sau thời điểm bắt đầu."));
    }
}

internal sealed class AssignmentHandlers(
    IAssetDbContext db,
    ICurrentUser currentUser,
    AssetAccess access,
    IOrganizationModuleApi organization,
    IHumanResourceModuleApi humanResource,
    ISecurityModuleApi security,
    Ems.Modules.Asset.Application.Eligibility.EligibilityService eligibility,
    TimeProvider clock) :
    IQueryHandler<ListEquipmentAssignmentsQuery, IReadOnlyList<EquipmentAssignmentDto>>,
    ICommandHandler<CreateEquipmentAssignmentCommand, EquipmentAssignmentDto>,
    ICommandHandler<AcceptEquipmentAssignmentCommand, EquipmentAssignmentDto>,
    ICommandHandler<ReturnEquipmentAssignmentCommand, EquipmentAssignmentDto>,
    ICommandHandler<CancelEquipmentAssignmentCommand, EquipmentAssignmentDto>
{
    public async Task<Result<IReadOnlyList<EquipmentAssignmentDto>>> Handle(ListEquipmentAssignmentsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeAsync(AssetPermissions.Equipment.Read, query.EquipmentId, cancellationToken))
            return CommonErrors.NotFound(nameof(Equipment));

        var items = await db.EquipmentAssignments.AsNoTracking().Where(a => a.EquipmentId == query.EquipmentId)
            .OrderBy(a => a.StartAt).ToListAsync(cancellationToken);
        if (query.At is { } at) items = items.Where(a => a.HoldsAt(at)).ToList();
        return Result.Success<IReadOnlyList<EquipmentAssignmentDto>>(items.Select(a => a.ToDto()).ToList());
    }

    public async Task<Result<EquipmentAssignmentDto>> Handle(CreateEquipmentAssignmentCommand command, CancellationToken cancellationToken)
    {
        var equipment = await access.FindAsync(AssetPermissions.EquipmentAssignment.Manage, command.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        if (equipment.IsDisposed) return AssetErrors.EquipmentDisposed;
        if (!equipment.IsActive) return AssetErrors.EquipmentNotActive;
        if (!equipment.IsUsable) return AssetErrors.EquipmentNotOperational;

        if (!await organization.DepartmentExistsAsync(command.DepartmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Department", "departmentId");
        if (command.EmployeeId is { } employeeId && !await humanResource.EmployeeExistsAsync(employeeId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Employee", "employeeId");

        var assignment = EquipmentAssignment.Create(currentUser.CompanyId, equipment.Id, command.EmployeeId, command.DepartmentId,
            command.StartAt, command.EndAt);
        var existing = await db.EquipmentAssignments.Where(a => a.EquipmentId == equipment.Id).ToListAsync(cancellationToken);
        if (AssignmentRules.Overlaps(existing, assignment.Period)) return AssetErrors.AssignmentOverlap;
        // C10: thiết bị phải kiểm định/hiệu chuẩn → chỉ bàn giao khi Eligible (nhật ký đánh giá lưu cả khi bị chặn).
        if (!await AssignmentEligibility.IsEligibleAsync(db, eligibility, equipment, command.StartAt, command.EndAt, cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
            return AssetErrors.AssignmentNotEligible;
        }

        // Khóa lạc quan trên thiết bị: hai biên bản song song không cùng vượt kiểm tra chồng lấn (FR-AST-003).
        db.LockForUpdate(equipment);
        db.EquipmentAssignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        return assignment.ToDto();
    }

    public async Task<Result<EquipmentAssignmentDto>> Handle(AcceptEquipmentAssignmentCommand command, CancellationToken cancellationToken)
    {
        var assignment = await db.EquipmentAssignments.FirstOrDefaultAsync(a => a.Id == command.AssignmentId, cancellationToken);
        if (assignment is null) return CommonErrors.NotFound(nameof(EquipmentAssignment));

        // Người nhận: nhân viên được giao; giao cho đơn vị (không có nhân viên) thì người phụ trách đơn vị.
        var me = await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        var receiver = assignment.EmployeeId ?? await organization.GetDepartmentManagerEmployeeIdAsync(assignment.DepartmentId, cancellationToken);
        if (me is null || receiver != me) return AssetErrors.AssignmentNotReceiver;

        var version = db.CheckAndTrackVersion(assignment, command.RowVersion);
        if (version.IsFailure) return version.Error;
        // C10 + AGENTS.md quy tắc 4: kiểm tra lại lúc nhận bàn giao (bắt đầu dùng), từ thời điểm nhận thực tế.
        var equipment = await db.Equipment.FirstAsync(e => e.Id == assignment.EquipmentId, cancellationToken);
        var from = clock.GetUtcNow() > assignment.StartAt ? clock.GetUtcNow() : assignment.StartAt;
        if (assignment.EndAt is not { } end || end > from)
        {
            if (!await AssignmentEligibility.IsEligibleAsync(db, eligibility, equipment, from, assignment.EndAt, cancellationToken))
            {
                await db.SaveChangesAsync(cancellationToken); // chỉ lưu nhật ký đánh giá; biên bản giữ chờ nhận
                return AssetErrors.AssignmentNotEligible;
            }
        }
        assignment.Accept();
        await db.SaveChangesAsync(cancellationToken);
        return assignment.ToDto();
    }

    public async Task<Result<EquipmentAssignmentDto>> Handle(ReturnEquipmentAssignmentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.AssignmentId, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var (assignment, equipment) = loaded.Value;

        var now = clock.GetUtcNow();
        var endAt = command.EndAt ?? now;
        // Trả muộn hơn hạn mượn: khoảng mới không được chồng bàn giao kế tiếp (FR-AST-003).
        if (assignment.EndAt is null || endAt > assignment.EndAt)
        {
            var others = await db.EquipmentAssignments.Where(a => a.EquipmentId == assignment.EquipmentId && a.Id != assignment.Id)
                .ToListAsync(cancellationToken);
            if (endAt > assignment.StartAt && AssignmentRules.Overlaps(others, TimePeriod.Create(assignment.StartAt, endAt)))
                return AssetErrors.AssignmentOverlap;
        }

        assignment.Return(endAt, now);
        db.LockForUpdate(equipment);
        await db.SaveChangesAsync(cancellationToken);
        return assignment.ToDto();
    }

    public async Task<Result<EquipmentAssignmentDto>> Handle(CancelEquipmentAssignmentCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.AssignmentId, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Assignment.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.Assignment.ToDto();
    }

    private async Task<Result<(EquipmentAssignment Assignment, Equipment Equipment)>> LoadAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var assignment = await db.EquipmentAssignments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (assignment is null) return CommonErrors.NotFound(nameof(EquipmentAssignment));
        var equipment = await access.FindAsync(AssetPermissions.EquipmentAssignment.Manage, assignment.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(EquipmentAssignment));
        var version = db.CheckAndTrackVersion(assignment, rowVersion);
        if (version.IsFailure) return version.Error;
        return (assignment, equipment);
    }
}

// ---- Bảo trì phòng ngừa (FR-AST-004), báo hỏng và sửa chữa (FR-AST-005) ----

[RequirePermission(AssetPermissions.Equipment.Read)]
public sealed record ListMaintenanceRequestsQuery(Guid EquipmentId) : IQuery<IReadOnlyList<MaintenanceRequestDto>>;

/// <summary>Báo hỏng (Breakdown) đưa thiết bị về Faulty ngay; bảo trì phòng ngừa (Preventive) cần ngày đến hạn.</summary>
[RequirePermission(AssetPermissions.MaintenanceRequest.Create)]
public sealed record CreateMaintenanceRequestCommand(Guid EquipmentId, MaintenanceRequestType Type, DateOnly? DueDate) : ICommand<MaintenanceRequestDto>;

[RequirePermission(AssetPermissions.MaintenanceRequest.Process)]
public sealed record StartMaintenanceRequestCommand(Guid Id, byte[] RowVersion) : ICommand<MaintenanceRequestDto>;

/// <summary>FR-AST-004/005: hoàn thành có kết quả; <paramref name="Restored"/> = xác nhận khôi phục để thiết bị trở lại Operational.</summary>
[RequirePermission(AssetPermissions.MaintenanceRequest.Process)]
public sealed record CompleteMaintenanceRequestCommand(Guid Id, byte[] RowVersion, string Result, decimal? Cost, bool Restored)
    : ICommand<MaintenanceRequestDto>;

[RequirePermission(AssetPermissions.MaintenanceRequest.Process)]
public sealed record CancelMaintenanceRequestCommand(Guid Id, byte[] RowVersion) : ICommand<MaintenanceRequestDto>;

internal sealed class CompleteMaintenanceRequestValidator : AbstractValidator<CompleteMaintenanceRequestCommand>
{
    public CompleteMaintenanceRequestValidator()
    {
        RuleFor(x => x.Result).RequiredText(4000);
        RuleFor(x => x.Cost).GreaterThanOrEqualTo(0).When(x => x.Cost.HasValue);
    }
}

internal sealed class MaintenanceHandlers(IAssetDbContext db, ICurrentUser currentUser, AssetAccess access, TimeProvider clock) :
    IQueryHandler<ListMaintenanceRequestsQuery, IReadOnlyList<MaintenanceRequestDto>>,
    ICommandHandler<CreateMaintenanceRequestCommand, MaintenanceRequestDto>,
    ICommandHandler<StartMaintenanceRequestCommand, MaintenanceRequestDto>,
    ICommandHandler<CompleteMaintenanceRequestCommand, MaintenanceRequestDto>,
    ICommandHandler<CancelMaintenanceRequestCommand, MaintenanceRequestDto>
{
    public async Task<Result<IReadOnlyList<MaintenanceRequestDto>>> Handle(ListMaintenanceRequestsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeAsync(AssetPermissions.Equipment.Read, query.EquipmentId, cancellationToken))
            return CommonErrors.NotFound(nameof(Equipment));
        var items = await db.MaintenanceRequests.AsNoTracking().Where(r => r.EquipmentId == query.EquipmentId)
            .OrderByDescending(r => r.CreatedAt).Select(MaintenanceRequestMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<MaintenanceRequestDto>>(items);
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(CreateMaintenanceRequestCommand command, CancellationToken cancellationToken)
    {
        var equipment = await access.FindAsync(AssetPermissions.MaintenanceRequest.Create, command.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        if (!equipment.IsActive) return equipment.IsDisposed ? AssetErrors.EquipmentDisposed : AssetErrors.EquipmentNotActive;

        var request = MaintenanceRequest.Create(currentUser.CompanyId, equipment.Id, command.Type, command.DueDate);
        // FR-AST-005: báo hỏng → thiết bị dừng (Faulty) ngay, kể cả khi đang có lịch: lần kiểm tra kế tiếp sẽ chặn (BR-EQC-02).
        if (command.Type == MaintenanceRequestType.Breakdown && equipment.TechnicalStatus == EquipmentTechnicalStatus.Operational)
            equipment.ChangeTechnicalStatus(EquipmentTechnicalStatus.Faulty);
        db.MaintenanceRequests.Add(request);
        // C10: báo hỏng → báo người đã đặt lịch chưa kết thúc (Outbox, cùng giao dịch).
        if (command.Type == MaintenanceRequestType.Breakdown)
            request.RaiseBookingHoldersAlert(await BookingHolders.OpenAsync(db, equipment.Id, clock.GetUtcNow(), cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        return request.ToDto();
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(StartMaintenanceRequestCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var (request, equipment) = loaded.Value;

        request.Start();
        equipment.ChangeTechnicalStatus(EquipmentTechnicalStatus.Under_Maintenance);
        await db.SaveChangesAsync(cancellationToken);
        return request.ToDto();
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(CompleteMaintenanceRequestCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var (request, equipment) = loaded.Value;

        request.Complete(command.Result, command.Cost);
        var others = await db.MaintenanceRequests.Where(r => r.EquipmentId == equipment.Id && r.Id != request.Id).ToListAsync(cancellationToken);
        equipment.ChangeTechnicalStatus(MaintenanceRequest.StatusAfter(others, command.Restored));
        // FR-AST-004: người xác nhận = người hoàn thành (Updated_By); ghi rõ xác nhận khôi phục vào Audit_Log.
        db.RecordAccess("Maintenance_Request", request.Id, "Complete", new { restored = command.Restored, equipmentStatus = equipment.TechnicalStatus });
        await db.SaveChangesAsync(cancellationToken);
        return request.ToDto();
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(CancelMaintenanceRequestCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        // Hủy yêu cầu không phải xác nhận khôi phục: thiết bị giữ nguyên tình trạng (FR-AST-005).
        loaded.Value.Request.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.Request.ToDto();
    }

    private async Task<Result<(MaintenanceRequest Request, Equipment Equipment)>> LoadAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var request = await db.MaintenanceRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(MaintenanceRequest));
        var equipment = await access.FindAsync(AssetPermissions.MaintenanceRequest.Process, request.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(MaintenanceRequest));
        var version = db.CheckAndTrackVersion(request, rowVersion);
        if (version.IsFailure) return version.Error;
        return (request, equipment);
    }
}
