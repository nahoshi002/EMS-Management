using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.HumanResource.Application.Personnel;

// C2 – chốt 2026-12-12 (SQ01 "Được phê duyệt → Tạo việc cấp quyền và bàn giao, Ghi việc đào tạo tiếp nhận, Theo dõi từng việc hoàn thành"; AC01 "Giao
// đồng thời các việc theo checklist"): duyệt tiếp nhận nhân viên (hồ sơ nhân viên hoặc hợp đồng chính đầu tiên) tự tạo 3 việc cần làm.

/// <summary>
/// Người phụ trách theo loại việc = tài khoản có quyền tương ứng với phạm vi phủ đơn vị chính của nhân viên (toàn công ty hoặc đúng đơn vị).
/// Mã quyền thuộc IAM/AST/TRN – ghi dạng chuỗi, HR không tham chiếu project của phân hệ đó.
/// </summary>
public static class HiringTaskOwners
{
    /// <summary>Cấp tài khoản: người có quyền tạo tài khoản (IAM.User.Create).</summary>
    public const string AccountProvisioning = "IAM.User.Create";

    /// <summary>Bàn giao thiết bị: quản lý tài sản của khoa = quyền quản lý giao/nhận thiết bị (AST.EquipmentAssignment.Manage) phủ khoa.</summary>
    public const string EquipmentHandover = "AST.EquipmentAssignment.Manage";

    /// <summary>Đào tạo hội nhập: phụ trách đào tạo = quyền quản lý ghi danh đào tạo (TRN.TrainingEnrollment.Manage) phủ khoa.</summary>
    public const string InductionTraining = "TRN.TrainingEnrollment.Manage";

    public static string PermissionOf(EmployeeHiringTaskType type) => type switch
    {
        EmployeeHiringTaskType.Account_Provisioning => AccountProvisioning,
        EmployeeHiringTaskType.Equipment_Handover => EquipmentHandover,
        _ => InductionTraining,
    };
}

/// <summary>
/// Lập việc tiếp nhận (gọi trong bộ áp kết quả duyệt – chạy trong Worker từ sự kiện Outbox, cùng lần lưu với hồ sơ được duyệt). Idempotent: loại việc đã có
/// của nhân viên thì bỏ qua (khóa duy nhất Employee_ID + loại chặn trùng khi hai lần duyệt chạy song song).
/// Không tìm được người có quyền → giao người lập hồ sơ được duyệt, ghi nhật ký; không có cả người lập → báo lỗi + Audit_Log, không tạo việc.
/// </summary>
internal sealed class HiringTaskPlanner(IHumanResourceDbContext db, ISecurityModuleApi security, TimeProvider clock, ILogger<HiringTaskPlanner> logger)
{
    public async Task<int> PlanAsync(Guid companyId, Guid employeeId, Guid? approvedRecordCreator, CancellationToken cancellationToken)
    {
        var existing = await db.EmployeeHiringTasks.Where(t => t.EmployeeId == employeeId).Select(t => t.Type).ToListAsync(cancellationToken);
        var missing = Enum.GetValues<EmployeeHiringTaskType>().Except(existing).ToList();
        if (missing.Count == 0) return 0;

        var today = clock.GetLocalToday();
        var department = await db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.EmployeeId == employeeId && a.IsPrimary && (a.EffectiveTo == null || a.EffectiveTo > today))
            .OrderBy(a => a.EffectiveFrom).Select(a => (Guid?)a.DepartmentId).FirstOrDefaultAsync(cancellationToken);

        var created = 0;
        foreach (var type in missing)
        {
            var permission = HiringTaskOwners.PermissionOf(type);
            var candidates = await security.GetActiveUserIdsWithPermissionAsync(permission, department, cancellationToken);
            Guid owner;
            if (candidates.Count > 0) owner = candidates[0];
            else if (approvedRecordCreator is { } creator && creator != Guid.Empty)
            {
                logger.LogWarning("Nhân viên {EmployeeId}: không có tài khoản có quyền {Permission} phủ đơn vị {DepartmentId} – việc {Type} giao người lập hồ sơ {UserId}.",
                    employeeId, permission, department, type, creator);
                db.RecordAccess(nameof(EmployeeHiringTask), null, "Owner_Fallback_To_Preparer",
                    new { employeeId, type = type.ToString(), permission, departmentId = department, ownerUserId = creator });
                owner = creator;
            }
            else
            {
                logger.LogError("Nhân viên {EmployeeId}: việc tiếp nhận {Type} không có người phụ trách (không ai có quyền {Permission}, không rõ người lập).",
                    employeeId, type, permission);
                db.RecordAccess(nameof(EmployeeHiringTask), null, "Owner_Not_Found",
                    new { employeeId, type = type.ToString(), permission, departmentId = department });
                continue;
            }
            db.EmployeeHiringTasks.Add(EmployeeHiringTask.Create(companyId, employeeId, owner, type, null, candidates));
            created++;
        }
        return created;
    }
}

/// <summary>Việc tiếp nhận: của tôi (người phụ trách) hoặc của một nhân viên (theo phạm vi quyền xem thử việc/tiếp nhận).</summary>
[AllowAuthenticated]
public sealed record ListHiringTasksQuery(Guid? EmployeeId, bool Mine, bool OpenOnly) : IQuery<IReadOnlyList<EmployeeHiringTaskViewDto>>;

/// <summary>Người phụ trách (hoặc nhân sự có quyền quản lý tiếp nhận trong phạm vi) đánh dấu xong; văn bản bằng chứng không bắt buộc.</summary>
[AllowAuthenticated]
public sealed record CompleteHiringTaskCommand(Guid Id, byte[] RowVersion, Guid? EvidenceDocumentId) : ICommand<EmployeeHiringTaskViewDto>;

/// <summary>Miễn việc (lý do ghi Audit_Log) – chỉ nhân sự có quyền quản lý tiếp nhận.</summary>
[RequirePermission(HumanResourcePermissions.Probation.Manage)]
public sealed record WaiveHiringTaskCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<EmployeeHiringTaskViewDto>;

internal sealed class WaiveHiringTaskValidator : AbstractValidator<WaiveHiringTaskCommand>
{
    public WaiveHiringTaskValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class HiringTaskHandlers(IHumanResourceDbContext db, PersonnelAccess access, PeopleDirectory people) :
    IQueryHandler<ListHiringTasksQuery, IReadOnlyList<EmployeeHiringTaskViewDto>>,
    ICommandHandler<CompleteHiringTaskCommand, EmployeeHiringTaskViewDto>,
    ICommandHandler<WaiveHiringTaskCommand, EmployeeHiringTaskViewDto>
{
    public async Task<Result<IReadOnlyList<EmployeeHiringTaskViewDto>>> Handle(ListHiringTasksQuery query, CancellationToken cancellationToken)
    {
        var me = access.Me;
        var scoped = await access.HasAsync(HumanResourcePermissions.Probation.Read, cancellationToken)
            ? await access.EmployeeIdsAsync(HumanResourcePermissions.Probation.Read, cancellationToken)
            : null;
        var tasks = scoped is null || query.Mine
            ? db.EmployeeHiringTasks.AsNoTracking().Where(t => t.OwnerUserId == me)
            : db.EmployeeHiringTasks.AsNoTracking().Where(t => t.OwnerUserId == me || scoped.Contains(t.EmployeeId));
        if (query.EmployeeId is { } employee) tasks = tasks.Where(t => t.EmployeeId == employee);
        if (query.OpenOnly) tasks = tasks.Where(t => t.Status == EmployeeHiringTaskStatus.Open);
        var items = await tasks.OrderBy(t => t.Status).ThenBy(t => t.CreatedAt).Take(500).ToListAsync(cancellationToken);
        return Result.Success(await ViewsAsync(items, cancellationToken));
    }

    public async Task<Result<EmployeeHiringTaskViewDto>> Handle(CompleteHiringTaskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, manageOnly: false, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var task = loaded.Value;
        if (command.EvidenceDocumentId is { } doc && !await access.DocumentExistsAsync(doc, cancellationToken))
            return CommonErrors.ReferenceNotFound("Document", "evidenceDocumentId");
        task.Complete(command.EvidenceDocumentId);
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewsAsync([task], cancellationToken))[0];
    }

    public async Task<Result<EmployeeHiringTaskViewDto>> Handle(WaiveHiringTaskCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.Id, command.RowVersion, manageOnly: true, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var task = loaded.Value;
        task.Waive();
        db.RecordAccess(nameof(EmployeeHiringTask), task.Id, "Waive", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewsAsync([task], cancellationToken))[0];
    }

    private async Task<Result<EmployeeHiringTask>> LoadAsync(Guid id, byte[] rowVersion, bool manageOnly, CancellationToken cancellationToken)
    {
        var task = await db.EmployeeHiringTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(EmployeeHiringTask));
        var manager = await access.CanSeeEmployeeAsync(HumanResourcePermissions.Probation.Manage, task.EmployeeId, cancellationToken);
        if (!manager && (manageOnly || task.OwnerUserId != access.Me))
            return task.OwnerUserId == access.Me || await access.CanSeeEmployeeAsync(HumanResourcePermissions.Probation.Read, task.EmployeeId, cancellationToken)
                ? PersonnelErrors.NotTaskOwner
                : CommonErrors.NotFound(nameof(EmployeeHiringTask));
        var version = db.CheckAndTrackVersion(task, rowVersion);
        if (version.IsFailure) return version.Error;
        return task.IsOpen ? task : PersonnelErrors.TaskNotOpen;
    }

    private async Task<IReadOnlyList<EmployeeHiringTaskViewDto>> ViewsAsync(IReadOnlyList<EmployeeHiringTask> items, CancellationToken cancellationToken)
    {
        var employeeIds = items.Select(t => t.EmployeeId).Distinct().ToList();
        var employees = await db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => $"{e.Code} – {e.Name}", cancellationToken);
        var owners = await people.NamesAsync(items.Select(t => t.OwnerUserId), cancellationToken);
        return items.Select(t => new EmployeeHiringTaskViewDto(t.ToDto(), employees.GetValueOrDefault(t.EmployeeId) ?? "", owners.GetValueOrDefault(t.OwnerUserId)))
            .ToList();
    }
}
