using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Branches;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Branches;

// Chốt 2026-11-28: duyệt theo cấp quản lý cần "Trưởng chi nhánh" – sổ 06 Branch chưa có cột người phụ trách → bảng mở rộng Branch_Manager.

/// <summary>Người phụ trách chi nhánh hiện tại (null nếu chưa gán).</summary>
[RequirePermission(OrganizationPermissions.Branch.Read)]
public sealed record GetBranchManagerQuery(Guid BranchId) : IQuery<BranchManagerInfo>;

/// <summary>Gán / bỏ (EmployeeId = null) người phụ trách chi nhánh. Không ảnh hưởng quy trình đang chạy (người duyệt chốt lúc trình).</summary>
[RequirePermission(OrganizationPermissions.Branch.Update)]
public sealed record SetBranchManagerCommand(Guid BranchId, Guid? EmployeeId) : ICommand<BranchManagerInfo>;

public sealed record BranchManagerInfo(Guid BranchId, Guid? EmployeeId);

internal sealed class BranchManagerHandlers(IOrganizationDbContext db, ICurrentUser currentUser, IHumanResourceModuleApi humanResource) :
    IQueryHandler<GetBranchManagerQuery, BranchManagerInfo>,
    ICommandHandler<SetBranchManagerCommand, BranchManagerInfo>
{
    public async Task<Result<BranchManagerInfo>> Handle(GetBranchManagerQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Branches.AnyAsync(b => b.Id == query.BranchId, cancellationToken)) return CommonErrors.NotFound(nameof(Branch));
        var employee = await db.BranchManagers.AsNoTracking().Where(m => m.BranchId == query.BranchId)
            .Select(m => m.EmployeeId).FirstOrDefaultAsync(cancellationToken);
        return new BranchManagerInfo(query.BranchId, employee);
    }

    public async Task<Result<BranchManagerInfo>> Handle(SetBranchManagerCommand command, CancellationToken cancellationToken)
    {
        if (!await db.Branches.AnyAsync(b => b.Id == command.BranchId, cancellationToken)) return CommonErrors.NotFound(nameof(Branch));
        // Người phụ trách thuộc HR: kiểm tra qua hợp đồng công khai (không có FK xuyên phân hệ).
        if (command.EmployeeId is { } e && !await humanResource.EmployeeExistsAsync(e, cancellationToken))
            return CommonErrors.ReferenceNotFound("Employee", "employeeId");

        var row = await db.BranchManagers.FirstOrDefaultAsync(m => m.BranchId == command.BranchId, cancellationToken);
        if (row is null) db.BranchManagers.Add(BranchManager.Create(currentUser.CompanyId, command.BranchId, command.EmployeeId));
        else row.Assign(command.EmployeeId);
        await db.SaveChangesAsync(cancellationToken);
        return new BranchManagerInfo(command.BranchId, command.EmployeeId);
    }
}
