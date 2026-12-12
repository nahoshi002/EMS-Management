using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Branches;
using Ems.Modules.Organization.Domain.Departments;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Departments;

// API-ORG-01..04 · FR-ORG-002 (cây phòng ban, người phụ trách, ngày hiệu lực), BR-ORG-01 (không vòng lặp), BR-DATA-01.
// API-ORG-05 Submit: DepartmentWorkflow.cs (thành lập qua duyệt). Chưa cài: API-ORG-06 Report.

[RequirePermission(OrganizationPermissions.Department.Read)]
public sealed record ListDepartmentsQuery(
    PageRequest Page, string? Search, OrganizationStatus? Status, Guid? BranchId, Guid? ParentDepartmentId, DateOnly? EffectiveOn)
    : IQuery<PagedResult<DepartmentDto>>;

internal sealed class ListDepartmentsHandler(IOrganizationDbContext db) : IQueryHandler<ListDepartmentsQuery, PagedResult<DepartmentDto>>
{
    /// <summary>Dùng chung với bộ xuất (lọc theo cột, ADR-0011).</summary>
    internal static readonly SortMap<Department> Sort = new SortMap<Department>()
        .Add("code", d => d.Code).Add("name", d => d.Name).Add("status", d => d.Status)
        .Add("effectiveFrom", d => d.EffectiveFrom).Add("createdAt", d => d.CreatedAt)
        .Default("code");

    public Task<Result<PagedResult<DepartmentDto>>> Handle(ListDepartmentsQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        var on = query.EffectiveOn ?? default;
        return db.Departments.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), d => d.Code.Contains(search!) || d.Name.Contains(search!))
            .WhereIf(query.Status.HasValue, d => d.Status == query.Status)
            .WhereIf(query.BranchId.HasValue, d => d.BranchId == query.BranchId)
            .WhereIf(query.ParentDepartmentId.HasValue, d => d.ParentDepartmentId == query.ParentDepartmentId)
            .WhereIf(query.EffectiveOn.HasValue, d => d.EffectiveFrom <= on && (d.EffectiveTo == null || d.EffectiveTo > on))
            .ToPageAsync(query.Page, Sort, Mappings.DepartmentProjection, cancellationToken);
    }
}

[RequirePermission(OrganizationPermissions.Department.Read)]
public sealed record GetDepartmentQuery(Guid Id) : IQuery<DepartmentDto>;

internal sealed class GetDepartmentHandler(IOrganizationDbContext db) : IQueryHandler<GetDepartmentQuery, DepartmentDto>
{
    public async Task<Result<DepartmentDto>> Handle(GetDepartmentQuery query, CancellationToken cancellationToken)
    {
        var department = await db.Departments.AsNoTracking().Where(d => d.Id == query.Id)
            .Select(Mappings.DepartmentProjection).FirstOrDefaultAsync(cancellationToken);
        return department is null ? CommonErrors.NotFound(nameof(Department)) : department;
    }
}

/// <summary>Cây phòng ban tại một ngày (FR-ORG-002 "hiển thị đúng cây sau khi thay đổi").</summary>
[RequirePermission(OrganizationPermissions.Department.Read)]
public sealed record GetDepartmentTreeQuery(DateOnly? EffectiveOn, bool IncludeInactive) : IQuery<IReadOnlyList<DepartmentTreeNode>>;

internal sealed class GetDepartmentTreeHandler(IOrganizationDbContext db) : IQueryHandler<GetDepartmentTreeQuery, IReadOnlyList<DepartmentTreeNode>>
{
    public async Task<Result<IReadOnlyList<DepartmentTreeNode>>> Handle(GetDepartmentTreeQuery query, CancellationToken cancellationToken)
    {
        var on = query.EffectiveOn ?? default;
        var rows = await db.Departments.AsNoTracking()
            .WhereIf(!query.IncludeInactive, d => d.Status == OrganizationStatus.Active)
            .WhereIf(query.EffectiveOn.HasValue, d => d.EffectiveFrom <= on && (d.EffectiveTo == null || d.EffectiveTo > on))
            .OrderBy(d => d.Code)
            .Select(d => new { d.Id, d.ParentDepartmentId, d.Code, d.Name, d.Status, d.EffectiveFrom, d.EffectiveTo })
            .ToListAsync(cancellationToken);

        var ids = rows.Select(r => r.Id).ToHashSet();
        var children = rows.ToLookup(r => r.ParentDepartmentId is { } p && ids.Contains(p) ? p : (Guid?)null);

        IReadOnlyList<DepartmentTreeNode> Build(Guid? parentId, HashSet<Guid> path) =>
            children[parentId]
                .Where(r => path.Add(r.Id)) // chặn dữ liệu lỗi có vòng lặp
                .Select(r => new DepartmentTreeNode(r.Id, r.Code, r.Name, r.Status.ToString(), r.EffectiveFrom, r.EffectiveTo,
                    Build(r.Id, path)))
                .ToList();

        return Result.Success(Build(null, []));
    }
}

[RequirePermission(OrganizationPermissions.Department.Create)]
public sealed record CreateDepartmentCommand(
    string Code, string Name, Guid? BranchId, Guid? ParentDepartmentId,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, Guid? ManagerEmployeeId) : ICommand<DepartmentDto>;

[RequirePermission(OrganizationPermissions.Department.Update)]
public sealed record UpdateDepartmentCommand(
    Guid Id, byte[] RowVersion, string Code, string Name, Guid? BranchId, Guid? ParentDepartmentId,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, Guid? ManagerEmployeeId) : ICommand<DepartmentDto>;

[RequirePermission(OrganizationPermissions.Department.Update)]
public sealed record ChangeDepartmentStatusCommand(Guid Id, byte[] RowVersion, OrganizationStatus Status) : ICommand<DepartmentDto>;

internal sealed class CreateDepartmentValidator : AbstractValidator<CreateDepartmentCommand>
{
    public CreateDepartmentValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.BranchId).OptionalId();
        RuleFor(x => x.ParentDepartmentId).OptionalId();
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom).When(x => x.EffectiveTo.HasValue)
            .WithMessage(_ => Texts.T("Ngày kết thúc phải sau ngày bắt đầu."));
    }
}

internal sealed class UpdateDepartmentValidator : AbstractValidator<UpdateDepartmentCommand>
{
    public UpdateDepartmentValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.BranchId).OptionalId();
        RuleFor(x => x.ParentDepartmentId).OptionalId();
        RuleFor(x => x.EffectiveTo).GreaterThan(x => x.EffectiveFrom).When(x => x.EffectiveTo.HasValue)
            .WithMessage(_ => Texts.T("Ngày kết thúc phải sau ngày bắt đầu."));
    }
}

internal sealed class DepartmentCommandHandlers(
    IOrganizationDbContext db,
    ICurrentUser currentUser,
    Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi humanResource) :
    ICommandHandler<CreateDepartmentCommand, DepartmentDto>,
    ICommandHandler<UpdateDepartmentCommand, DepartmentDto>,
    ICommandHandler<ChangeDepartmentStatusCommand, DepartmentDto>
{
    public async Task<Result<DepartmentDto>> Handle(CreateDepartmentCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.Departments.AnyAsync(d => d.Code == code, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Department), code);

        var references = await CheckReferencesAsync(command.BranchId, command.ParentDepartmentId, command.ManagerEmployeeId, cancellationToken);
        if (references.IsFailure) return references.Error;

        var department = Department.Create(currentUser.CompanyId, code, command.Name, command.BranchId, command.ParentDepartmentId,
            command.EffectiveFrom, command.EffectiveTo, command.ManagerEmployeeId);
        db.Departments.Add(department);
        await db.SaveChangesAsync(cancellationToken);
        return department.ToDto();
    }

    public async Task<Result<DepartmentDto>> Handle(UpdateDepartmentCommand command, CancellationToken cancellationToken)
    {
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (department is null) return CommonErrors.NotFound(nameof(Department));

        var version = db.CheckAndTrackVersion(department, command.RowVersion);
        if (version.IsFailure) return version.Error;

        // C4 (chốt 2026-12-12, AC11): đơn vị đã thành lập đổi cấp trên/đổi tên qua phương án thay đổi có duyệt và ngày hiệu lực.
        if (!department.IsDraft && (command.ParentDepartmentId != department.ParentDepartmentId
                                    || !string.Equals(command.Name.Trim(), department.Name, StringComparison.Ordinal)))
            return OrganizationErrors.ChangePlanRequired;

        var code = command.Code.Trim();
        if (await db.Departments.AnyAsync(d => d.Code == code && d.Id != command.Id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Department), code);

        var references = await CheckReferencesAsync(command.BranchId, command.ParentDepartmentId, command.ManagerEmployeeId, cancellationToken);
        if (references.IsFailure) return references.Error;

        if (command.ParentDepartmentId != department.ParentDepartmentId)
        {
            var parentOf = await db.Departments.AsNoTracking()
                .Select(d => new { d.Id, d.ParentDepartmentId })
                .ToDictionaryAsync(d => d.Id, d => d.ParentDepartmentId, cancellationToken);
            department.ChangeParent(command.ParentDepartmentId, parentOf); // BR-ORG-01
            // Hai lệnh đổi cha song song (A→B và B→A) ghi hai dòng khác nhau: khóa dòng công ty để chúng tuần tự hóa → một bên 412, không tạo vòng.
            if (await db.Companies.FirstOrDefaultAsync(cancellationToken) is { } company) db.LockForUpdate(company);
        }

        department.UpdateDetails(code, command.Name, command.BranchId, command.EffectiveFrom, command.EffectiveTo,
            command.ManagerEmployeeId);
        await db.SaveChangesAsync(cancellationToken);
        return department.ToDto();
    }

    public async Task<Result<DepartmentDto>> Handle(ChangeDepartmentStatusCommand command, CancellationToken cancellationToken)
    {
        var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == command.Id, cancellationToken);
        if (department is null) return CommonErrors.NotFound(nameof(Department));

        var version = db.CheckAndTrackVersion(department, command.RowVersion);
        if (version.IsFailure) return version.Error;

        // C4 (chốt 2026-12-12, AC11): ngừng đơn vị đang hoạt động qua phương án thay đổi (duyệt + ngày hiệu lực + chặn khi còn nhân sự).
        if (department.Status == OrganizationStatus.Active && command.Status == OrganizationStatus.Inactive) return OrganizationErrors.ChangePlanRequired;

        department.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return department.ToDto();
    }

    /// <summary>BR-DATA-01: tham chiếu phải cùng công ty (bộ lọc công ty đảm bảo không thấy bản ghi công ty khác).</summary>
    private async Task<Result> CheckReferencesAsync(Guid? branchId, Guid? parentDepartmentId, Guid? managerEmployeeId,
        CancellationToken cancellationToken)
    {
        if (branchId is { } b && !await db.Branches.AnyAsync(x => x.Id == b, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Branch), "branchId");
        if (parentDepartmentId is { } p && !await db.Departments.AnyAsync(x => x.Id == p, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Department), "parentDepartmentId");
        // Người phụ trách thuộc HR: kiểm tra qua hợp đồng công khai (không có FK xuyên phân hệ).
        if (managerEmployeeId is { } m && !await humanResource.EmployeeExistsAsync(m, cancellationToken))
            return CommonErrors.ReferenceNotFound("Employee", "managerEmployeeId");
        return Result.Success();
    }
}
