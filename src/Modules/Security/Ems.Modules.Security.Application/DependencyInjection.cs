using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Roles;
using Ems.Modules.Security.Application.Services;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Security.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddSecurityApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, SecurityDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddSingleton<Services.PermissionDirectory>();
        services.AddScoped<Services.GrantResolver>();
        services.AddScoped<IPermissionService, PermissionService>();
        // Bộ nhớ tạm quyền 60 giây, tự xóa khi bảng quyền/phân công đổi (chốt 2026-11-29).
        services.AddSingleton<Services.PermissionCache>();
        services.AddSingleton<Ems.BuildingBlocks.Application.Persistence.IEntityChangeListener>(sp => sp.GetRequiredService<Services.PermissionCache>());
        services.AddScoped<ISecurityModuleApi, SecurityModuleApi>();
        services.AddScoped<Ems.BuildingBlocks.Application.Localization.IUserLanguages, Services.UserLanguages>(); // đa ngôn ngữ (ADR-0013)
        services.AddScoped<Credentials.PasswordSignInService>(); // KT-01
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        // Tên tài khoản trên tệp xuất: họ tên nhân viên gắn (qua hợp đồng HR), không gắn thì tên đăng nhập.
        services.AddExportNameLookup<IServiceProvider>(RefKinds.User, async (sp, ids, ct) =>
        {
            var users = await sp.GetRequiredService<Abstractions.ISecurityDbContext>().Users.AsNoTracking()
                .Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.LoginName, u.EmployeeId }).ToListAsync(ct);
            var employeeIds = users.Where(u => u.EmployeeId != null).Select(u => u.EmployeeId!.Value).Distinct().ToList();
            var employees = employeeIds.Count == 0
                ? new Dictionary<Guid, string>()
                : (await sp.GetRequiredService<Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi>()
                    .GetEmployeeContactsAsync(employeeIds, DateOnly.FromDateTime(DateTime.Today), ct)).ToDictionary(e => e.EmployeeId, e => e.Name);
            return users.ToDictionary(u => u.Id,
                u => u.EmployeeId is { } e && employees.TryGetValue(e, out var name) ? name : u.LoginName);
        });

        services.AddListExport<UserDto>("User", SecurityPermissions.User.Read, ["Search", "Status", "Type"],
            (f, page) =>
            {
                var status = f.Enum<UserStatus>("Status");
                if (status.IsFailure) return status.Error;
                var type = f.Enum<UserType>("Type");
                if (type.IsFailure) return type.Error;
                return ListExports.Paged(new ListUsersQuery(page, f.Text("Search"), status.Value, type.Value));
            },
            ListExports.Col<UserDto>("Tên đăng nhập", r => r.LoginName),
            ListExports.Col<UserDto>("Loại tài khoản", r => UserTypeLabel(r.Type)),
            ListExports.Ref<UserDto>("Nhân viên", r => r.EmployeeId, RefKinds.Employee),
            ListExports.Col<UserDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<RoleDto>("Role", SecurityPermissions.Role.Read, ["Search", "Status"],
            (f, page) =>
            {
                var status = f.Enum<RoleStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListRolesQuery(page, f.Text("Search"), status.Value));
            },
            ListExports.Col<RoleDto>("Mã", r => r.Code),
            ListExports.Col<RoleDto>("Tên", r => r.Name),
            ListExports.Col<RoleDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        // Màn SYS "Ủy quyền" (API /Delegation thuộc IAM); tên người dùng tra qua bộ tra tên User.
        services.AddArrayExport<DelegationDto>("Delegation", SecurityPermissions.Delegation.Read, ["User_ID", "Effective_Only"],
            f =>
            {
                var user = f.Guid("User_ID");
                if (user.IsFailure) return user.Error;
                return ListExports.Array(new ListDelegationsQuery(user.Value, bool.TryParse(f.Text("Effective_Only"), out var b) && b));
            },
            ListExports.Ref<DelegationDto>("Người ủy quyền", r => r.FromUserId, RefKinds.User),
            ListExports.Ref<DelegationDto>("Người được ủy quyền", r => r.ToUserId, RefKinds.User),
            ListExports.Col<DelegationDto>("Phạm vi", r => r.ScopeType == "All" ? "Tất cả loại hồ sơ" : r.ScopeType),
            ListExports.Col<DelegationDto>("Hiệu lực từ", r => r.EffectiveFrom, CellKind.DateTime),
            ListExports.Col<DelegationDto>("Đến", r => r.EffectiveTo, CellKind.DateTime),
            ListExports.Col<DelegationDto>("Trạng thái", r => StatusLabels.Of(r.IsEffective ? "Active" : r.Status)));
    }

    // Cùng nhãn với vi.user.types trên web.
    private static string UserTypeLabel(string type) => type switch
    {
        "Employee" => "Nhân viên",
        "Partner" => "Đối tác",
        "Service" => "Dịch vụ",
        _ => type,
    };
}
