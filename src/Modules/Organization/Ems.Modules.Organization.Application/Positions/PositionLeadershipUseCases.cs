using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Domain;
using Ems.Modules.Organization.Domain.Positions;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Positions;

// Chốt 2026-11-28: lãnh đạo đơn vị xác định theo chức danh (Trưởng / Phó) – sổ 06 Position chưa có cột → bảng mở rộng Position_Leadership.

/// <summary>Vai trò lãnh đạo của mọi chức danh đã gán (danh mục nhỏ, không phân trang).</summary>
[RequirePermission(OrganizationPermissions.Position.Read)]
public sealed record ListPositionLeadershipQuery : IQuery<IReadOnlyList<PositionLeadershipInfo>>;

/// <summary>
/// Gán vai trò Trưởng / Phó cho chức danh (Role = null: bỏ). Chỉ áp cho hồ sơ trình SAU khi đổi – quy trình đang chạy giữ người duyệt đã chốt.
/// </summary>
[RequirePermission(OrganizationPermissions.Position.Update)]
public sealed record SetPositionLeadershipCommand(Guid PositionId, string? Role) : ICommand<PositionLeadershipInfo>;

public sealed record PositionLeadershipInfo(Guid PositionId, string? Role);

internal sealed class PositionLeadershipHandlers(IOrganizationDbContext db, ICurrentUser currentUser) :
    IQueryHandler<ListPositionLeadershipQuery, IReadOnlyList<PositionLeadershipInfo>>,
    ICommandHandler<SetPositionLeadershipCommand, PositionLeadershipInfo>
{
    public async Task<Result<IReadOnlyList<PositionLeadershipInfo>>> Handle(ListPositionLeadershipQuery query, CancellationToken cancellationToken) =>
        await db.PositionLeaderships.AsNoTracking().Where(l => l.Role != null)
            .Select(l => new PositionLeadershipInfo(l.PositionId, l.Role)).ToListAsync(cancellationToken);

    public async Task<Result<PositionLeadershipInfo>> Handle(SetPositionLeadershipCommand command, CancellationToken cancellationToken)
    {
        var role = string.IsNullOrWhiteSpace(command.Role) ? null : command.Role.Trim();
        if (role is not null && !PositionLeadershipRoles.All.Contains(role))
            return Error.Validation("POSITION_LEADERSHIP_ROLE_INVALID", "Vai trò lãnh đạo phải là Head (trưởng) hoặc Deputy (phó).",
                new Dictionary<string, string[]> { ["role"] = ["Head hoặc Deputy."] });
        if (!await db.Positions.AnyAsync(p => p.Id == command.PositionId, cancellationToken)) return CommonErrors.NotFound(nameof(Position));

        var row = await db.PositionLeaderships.FirstOrDefaultAsync(l => l.PositionId == command.PositionId, cancellationToken);
        if (row is null) db.PositionLeaderships.Add(PositionLeadership.Create(currentUser.CompanyId, command.PositionId, role));
        else row.Change(role);
        await db.SaveChangesAsync(cancellationToken);
        return new PositionLeadershipInfo(command.PositionId, role);
    }
}
