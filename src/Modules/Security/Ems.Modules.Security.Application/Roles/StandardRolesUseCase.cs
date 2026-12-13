using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Application.Services;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Roles;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Roles;

/// <summary>Kết quả tạo bộ vai trò chuẩn: mã đã tạo mới và mã bỏ qua vì đã có (không ghi đè vai trò đang dùng).</summary>
public sealed record StandardRolesResultDto(IReadOnlyList<string> Created, IReadOnlyList<string> Skipped);

/// <summary>
/// Tạo bộ vai trò chuẩn theo 20 vai trò của ma trận sổ 06 (chủ dự án chốt 2026-12-10 "gom theo chức năng + vai trò chuẩn"). Chạy lại an toàn: mã vai trò đã có
/// thì bỏ qua, không sửa quyền của vai trò đang dùng. Quyền gán đúng như mẫu gợi ý (<see cref="RoleTemplateHandler"/>) – không bao giờ có quyền nhạy cảm (BR-IAM-02),
/// nên Quản trị kỹ thuật không mặc nhiên xem lương/hồ sơ hạn chế (AC12). Ma trận vẫn ghi "Cần xác nhận chủ nghiệp vụ": quản trị viên xem lại từng vai trò sau khi tạo.
/// </summary>
[RequirePermission(SecurityPermissions.Role.Create)]
[RequirePermission(SecurityPermissions.Role.Update)]
public sealed record CreateStandardRolesCommand : ICommand<StandardRolesResultDto>;

internal sealed class CreateStandardRolesHandler(ISecurityDbContext db, ICurrentUser currentUser, PermissionDirectory directory)
    : ICommandHandler<CreateStandardRolesCommand, StandardRolesResultDto>
{
    public async Task<Result<StandardRolesResultDto>> Handle(CreateStandardRolesCommand command, CancellationToken cancellationToken)
    {
        var templates = (await new RoleTemplateHandler(directory).Handle(new ListRoleTemplatesQuery(), cancellationToken)).Value;
        var existing = (await db.Roles.Select(r => r.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var permissionIds = await db.Permissions.ToDictionaryAsync(p => p.Code, p => p.Id, cancellationToken);
        var created = new List<string>();
        var skipped = new List<string>();
        foreach (var (code, name) in RoleTemplateData.Roles)
        {
            if (existing.Contains(code))
            {
                skipped.Add(code);
                continue;
            }
            var template = templates.Single(t => t.Code == code);
            // Tên lưu tiếng Việt gốc của sổ 06 (dữ liệu nghiệp vụ); giao diện tiếng Anh hiển thị tên do quản trị viên đặt.
            var role = Role.Create(currentUser.CompanyId, code, name);
            db.Roles.Add(role);
            var grants = new Dictionary<Guid, string>();
            foreach (var module in template.Modules)
                foreach (var permission in module.PermissionCodes)
                    if (permissionIds.TryGetValue(permission, out var id)) grants.TryAdd(id, module.Policy);
            // Quyền ngoài ô ma trận lấy phạm vi của ô cùng phân hệ (vd. Nhân viên tải tệp văn bản – bản thân); không có ô thì theo phân công.
            foreach (var permission in template.ExtraPermissionCodes)
                if (permissionIds.TryGetValue(permission, out var id))
                    grants.TryAdd(id, template.Modules.FirstOrDefault(m => m.Module == PermissionDirectory.ModuleOf(permission))?.Policy ?? RoleScopePolicies.Assignment);
            foreach (var (id, policy) in grants)
                db.RolePermissions.Add(RolePermission.Create(currentUser.CompanyId, role.Id, id, policy));
            created.Add(code);
        }
        await db.SaveChangesAsync(cancellationToken);
        return new StandardRolesResultDto(created, skipped);
    }
}
