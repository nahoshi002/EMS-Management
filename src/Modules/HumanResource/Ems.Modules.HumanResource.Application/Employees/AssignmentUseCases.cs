using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Employees;

// FR-HR-004 (biến động công tác, tra cứu tại ngày quá khứ), FR-ORG-006 (kiêm nhiệm), BR-HR-01 (một phân công chính), CL02.

[RequirePermission(HumanResourcePermissions.Employee.Read)]
public sealed record ListAssignmentsQuery(Guid EmployeeId, DateOnly? On) : IQuery<IReadOnlyList<EmployeeAssignmentDto>>;

internal sealed class ListAssignmentsHandler(IHumanResourceDbContext db, EmployeeAccess access)
    : IQueryHandler<ListAssignmentsQuery, IReadOnlyList<EmployeeAssignmentDto>>
{
    public async Task<Result<IReadOnlyList<EmployeeAssignmentDto>>> Handle(ListAssignmentsQuery query, CancellationToken cancellationToken)
    {
        var visible = await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken);
        if (!await visible.AnyAsync(e => e.Id == query.EmployeeId, cancellationToken)) return CommonErrors.NotFound(nameof(Employee));

        var on = query.On ?? default;
        var items = await db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.EmployeeId == query.EmployeeId)
            .Where(a => !query.On.HasValue || (a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on)))
            .OrderByDescending(a => a.IsPrimary).ThenByDescending(a => a.EffectiveFrom)
            .Select(EmployeeAssignmentMappings.Projection)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EmployeeAssignmentDto>>(items);
    }
}

[RequirePermission(HumanResourcePermissions.EmployeeAssignment.Manage)]
public sealed record CreateAssignmentCommand(
    Guid EmployeeId, Guid PositionId, Guid DepartmentId, bool IsPrimary, DateOnly EffectiveFrom, DateOnly? EffectiveTo)
    : ICommand<EmployeeAssignmentDto>;

[RequirePermission(HumanResourcePermissions.EmployeeAssignment.Manage)]
public sealed record EndAssignmentCommand(Guid EmployeeId, Guid AssignmentId, byte[] RowVersion, DateOnly EffectiveTo)
    : ICommand<EmployeeAssignmentDto>;

internal sealed class CreateAssignmentValidator : AbstractValidator<CreateAssignmentCommand>
{
    public CreateAssignmentValidator()
    {
        RuleFor(x => x.PositionId).NotEqual(Guid.Empty);
        RuleFor(x => x.DepartmentId).NotEqual(Guid.Empty);
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom).When(x => x.EffectiveTo.HasValue)
            .WithMessage(_ => Texts.T("Ngày kết thúc phải sau ngày bắt đầu."));
    }
}

internal sealed class AssignmentCommandHandlers(
    IHumanResourceDbContext db,
    ICurrentUser currentUser,
    EmployeeAccess access,
    IOrganizationModuleApi organization) :
    ICommandHandler<CreateAssignmentCommand, EmployeeAssignmentDto>,
    ICommandHandler<EndAssignmentCommand, EmployeeAssignmentDto>
{
    public async Task<Result<EmployeeAssignmentDto>> Handle(CreateAssignmentCommand command, CancellationToken cancellationToken)
    {
        var employee = await (await access.VisibleAsync(HumanResourcePermissions.EmployeeAssignment.Manage, cancellationToken))
            .FirstOrDefaultAsync(e => e.Id == command.EmployeeId, cancellationToken);
        if (employee is null) return CommonErrors.NotFound(nameof(Employee));

        // Gọi chéo ORG qua Contracts: vị trí và đơn vị phải thuộc cùng công ty (BR-DATA-01).
        if (!await organization.PositionExistsAsync(command.PositionId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Position", "positionId");
        if (!await organization.DepartmentExistsAsync(command.DepartmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound("Department", "departmentId");

        var candidate = EmployeeAssignment.Create(currentUser.CompanyId, employee.Id, command.PositionId, command.DepartmentId,
            command.IsPrimary, command.EffectiveFrom, command.EffectiveTo);
        var existing = await db.EmployeeAssignments.Where(a => a.EmployeeId == employee.Id).ToListAsync(cancellationToken);
        AssignmentRules.EnsureSinglePrimary(existing, candidate); // BR-HR-01

        // Khóa lạc quan trên Employee: hai lệnh phân công song song không thể cùng vượt qua kiểm tra BR-HR-01.
        db.LockForUpdate(employee);
        db.EmployeeAssignments.Add(candidate);
        await db.SaveChangesAsync(cancellationToken);
        return candidate.ToDto();
    }

    public async Task<Result<EmployeeAssignmentDto>> Handle(EndAssignmentCommand command, CancellationToken cancellationToken)
    {
        var visible = await access.VisibleAsync(HumanResourcePermissions.EmployeeAssignment.Manage, cancellationToken);
        if (!await visible.AnyAsync(e => e.Id == command.EmployeeId, cancellationToken)) return CommonErrors.NotFound(nameof(Employee));

        var assignment = await db.EmployeeAssignments
            .FirstOrDefaultAsync(a => a.Id == command.AssignmentId && a.EmployeeId == command.EmployeeId, cancellationToken);
        if (assignment is null) return CommonErrors.NotFound(nameof(EmployeeAssignment));

        var version = db.CheckAndTrackVersion(assignment, command.RowVersion);
        if (version.IsFailure) return version.Error;

        assignment.End(command.EffectiveTo);
        // Đổi phiên bản hồ sơ nhân viên: quy trình duyệt đã trình trên phân công cũ không còn khớp (AC01 – cần phân công chính khi phát hành).
        if (await db.Employees.FirstOrDefaultAsync(e => e.Id == command.EmployeeId, cancellationToken) is { } employee) db.LockForUpdate(employee);
        await db.SaveChangesAsync(cancellationToken);
        return assignment.ToDto();
    }
}
