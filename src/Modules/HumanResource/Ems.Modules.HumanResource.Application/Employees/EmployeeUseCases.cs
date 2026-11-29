using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Employees;

// API-HR-01..04 · FR-HR-001 (mã duy nhất trong công ty), FR-IAM-004 (phạm vi hồ sơ), FR-IAM-005 (số định danh hạn chế).
// API-HR-05 Submit: EmployeeWorkflow.cs (phát hành hồ sơ qua duyệt). Chưa cài: API-HR-06 Report, API-HR-07 hợp đồng (GĐ 3).

[RequirePermission(HumanResourcePermissions.Employee.Read)]
/// <param name="ContractExpiringDays">Có hợp đồng đang hiệu lực hết hạn trong N ngày tới – thẻ trang chủ HR.Contracts_Expiring.</param>
public sealed record ListEmployeesQuery(PageRequest Page, string? Search, EmployeeStatus? Status, Guid? DepartmentId, DateOnly? On, int? ContractExpiringDays = null)
    : IQuery<PagedResult<EmployeeDto>>;

internal sealed class ListEmployeesHandler(IHumanResourceDbContext db, EmployeeAccess access, TimeProvider clock)
    : IQueryHandler<ListEmployeesQuery, PagedResult<EmployeeDto>>
{
    /// <summary>Dùng chung với bộ xuất (lọc theo cột, ADR-0011).</summary>
    internal static readonly SortMap<Employee> Sort = new SortMap<Employee>()
        .Add("code", e => e.Code).Add("name", e => e.Name).Add("status", e => e.Status).Add("id", e => e.Id) // id: Filter=id=a|b tra tên theo lô (web EmployeeName)
        .Add("hireDate", e => e.HireDate).Add("createdAt", e => e.CreatedAt)
        .Default("code");

    public async Task<Result<PagedResult<EmployeeDto>>> Handle(ListEmployeesQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        var on = query.On ?? clock.GetLocalToday();
        var departmentId = query.DepartmentId;
        var assignments = db.EmployeeAssignments;

        var visible = await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken);
        var today = clock.GetLocalToday();
        var contractUntil = today.AddDays(query.ContractExpiringDays ?? 0);
        var page = await EmployeeListFilter.Apply(visible.AsNoTracking(), assignments, search, query.Status, departmentId, on)
            .WhereIf(query.ContractExpiringDays is not null, e => db.EmployeeContracts.Any(c => c.EmployeeId == e.Id && c.Status == EmployeeContractStatus.Active
                && c.EffectiveTo != null && c.EffectiveTo >= today && c.EffectiveTo <= contractUntil))
            .ToPageAsync(query.Page, Sort, EmployeeMappings.Projection, cancellationToken);
        if (page.IsFailure) return page.Error;

        return page.Value with { Items = await access.MaskAsync(page.Value.Items, cancellationToken) };
    }
}

/// <summary>Bộ lọc dùng chung cho API-HR-01 và xuất dữ liệu (SRS: "Xuất dữ liệu tuân cùng phạm vi quyền").</summary>
internal static class EmployeeListFilter
{
    public static IQueryable<Employee> Apply(IQueryable<Employee> visible, IQueryable<EmployeeAssignment> assignments,
        string? search, EmployeeStatus? status, Guid? departmentId, DateOnly on) =>
        visible
            // Tìm theo mã, tên, email – không tìm theo số định danh (FR-IAM-005: tìm kiếm cũng tuân quyền trường).
            .WhereIf(!string.IsNullOrEmpty(search), e => e.Code.Contains(search!) || e.Name.Contains(search!) || e.Email!.Contains(search!))
            .WhereIf(status.HasValue, e => e.Status == status)
            // FR-HR-004: nhân viên công tác tại đơn vị vào một ngày (kể cả ngày trong quá khứ).
            .WhereIf(departmentId.HasValue, e => assignments.Any(a => a.EmployeeId == e.Id && a.DepartmentId == departmentId
                                                                     && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on)));
}

[RequirePermission(HumanResourcePermissions.Employee.Read)]
public sealed record GetEmployeeQuery(Guid Id) : IQuery<EmployeeDto>;

internal sealed class GetEmployeeHandler(EmployeeAccess access) : IQueryHandler<GetEmployeeQuery, EmployeeDto>
{
    public async Task<Result<EmployeeDto>> Handle(GetEmployeeQuery query, CancellationToken cancellationToken)
    {
        var employee = await (await access.VisibleAsync(HumanResourcePermissions.Employee.Read, cancellationToken)).AsNoTracking()
            .Where(e => e.Id == query.Id).Select(EmployeeMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        if (employee is null) return CommonErrors.NotFound(nameof(Employee));
        return (await access.MaskAsync([employee], cancellationToken))[0];
    }
}

[RequirePermission(HumanResourcePermissions.Employee.Create)]
public sealed record CreateEmployeeCommand(
    string Code, string Name, DateOnly? BirthDate, string? Email, string? Phone, string? IdentityNumber, DateOnly? HireDate)
    : ICommand<EmployeeDto>;

[RequirePermission(HumanResourcePermissions.Employee.Update)]
public sealed record UpdateEmployeeCommand(
    Guid Id, byte[] RowVersion, string Code, string Name, DateOnly? BirthDate, string? Email, string? Phone, string? IdentityNumber,
    DateOnly? HireDate) : ICommand<EmployeeDto>;

[RequirePermission(HumanResourcePermissions.Employee.Update)]
public sealed record ChangeEmployeeStatusCommand(Guid Id, byte[] RowVersion, EmployeeStatus Status) : ICommand<EmployeeDto>;

internal sealed class CreateEmployeeValidator : AbstractValidator<CreateEmployeeCommand>
{
    public CreateEmployeeValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Email).OptionalText(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).OptionalText(30);
        RuleFor(x => x.IdentityNumber).OptionalText(50);
    }
}

internal sealed class UpdateEmployeeValidator : AbstractValidator<UpdateEmployeeCommand>
{
    public UpdateEmployeeValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Email).OptionalText(320).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).OptionalText(30);
        RuleFor(x => x.IdentityNumber).OptionalText(50);
    }
}

internal sealed class EmployeeCommandHandlers(IHumanResourceDbContext db, ICurrentUser currentUser, EmployeeAccess access) :
    ICommandHandler<CreateEmployeeCommand, EmployeeDto>,
    ICommandHandler<UpdateEmployeeCommand, EmployeeDto>,
    ICommandHandler<ChangeEmployeeStatusCommand, EmployeeDto>
{
    public async Task<Result<EmployeeDto>> Handle(CreateEmployeeCommand command, CancellationToken cancellationToken)
    {
        if (command.IdentityNumber is not null && !await access.CanTouchIdentityAsync(cancellationToken))
            return HumanResourceErrors.IdentityNumberRestricted;

        var code = command.Code.Trim();
        if (await db.Employees.AnyAsync(e => e.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Employee), code);

        var employee = Employee.Create(currentUser.CompanyId, code, command.Name, command.BirthDate, command.Email, command.Phone,
            command.IdentityNumber, command.HireDate);
        db.Employees.Add(employee);
        await db.SaveChangesAsync(cancellationToken);
        return employee.ToDto();
    }

    /// <summary>
    /// PATCH thay toàn bộ phần sửa được. Người không có quyền định danh: phải để identityNumber = null
    /// và giá trị đang lưu được giữ nguyên (không thể xóa trường mình không thấy).
    /// </summary>
    public async Task<Result<EmployeeDto>> Handle(UpdateEmployeeCommand command, CancellationToken cancellationToken)
    {
        var employee = await (await access.VisibleAsync(HumanResourcePermissions.Employee.Update, cancellationToken))
            .FirstOrDefaultAsync(e => e.Id == command.Id, cancellationToken);
        if (employee is null) return CommonErrors.NotFound(nameof(Employee));

        var version = db.CheckAndTrackVersion(employee, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var canTouchIdentity = await access.CanTouchIdentityAsync(cancellationToken)
                               && (await access.IdentityVisibleAsync([employee.Id], cancellationToken)).Count == 1;
        if (!canTouchIdentity && command.IdentityNumber is not null) return HumanResourceErrors.IdentityNumberRestricted;

        var code = command.Code.Trim();
        if (await db.Employees.AnyAsync(e => e.Code == code && e.Id != command.Id, cancellationToken))
            return CommonErrors.DuplicateCode(nameof(Employee), code);

        employee.UpdateProfile(code, command.Name, command.BirthDate, command.Email, command.Phone, command.HireDate);
        if (canTouchIdentity) employee.SetIdentityNumber(command.IdentityNumber);
        await db.SaveChangesAsync(cancellationToken);

        var dto = employee.ToDto();
        return canTouchIdentity ? dto : dto with { IdentityNumber = null };
    }

    public async Task<Result<EmployeeDto>> Handle(ChangeEmployeeStatusCommand command, CancellationToken cancellationToken)
    {
        var employee = await (await access.VisibleAsync(HumanResourcePermissions.Employee.Update, cancellationToken))
            .FirstOrDefaultAsync(e => e.Id == command.Id, cancellationToken);
        if (employee is null) return CommonErrors.NotFound(nameof(Employee));

        var version = db.CheckAndTrackVersion(employee, command.RowVersion);
        if (version.IsFailure) return version.Error;

        employee.ChangeStatus(command.Status);
        await db.SaveChangesAsync(cancellationToken);
        return (await access.MaskAsync([employee.ToDto()], cancellationToken))[0];
    }
}
