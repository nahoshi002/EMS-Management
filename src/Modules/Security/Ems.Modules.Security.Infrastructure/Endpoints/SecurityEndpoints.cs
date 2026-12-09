using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Security.Application.Credentials;
using Ems.Modules.Security.Application.Roles;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Ems.Modules.Security.Infrastructure.Endpoints;

internal static class SecurityEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        MapMe(api);
        MapUsers(api);
        MapRoles(api);
        MapPermissions(api);
        MapDelegations(api);
    }

    private static void MapDelegations(IEndpointRouteBuilder api)
    {
        var group = api.MapResource("Delegation", "IAM");

        group.MapGet("/", async ([FromQuery(Name = "User_ID")] Guid? userId, [FromQuery(Name = "Effective_Only")] bool? effectiveOnly,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDelegationsQuery(userId, effectiveOnly ?? false), ct)).ToOk(http))
            .WithSummary("FR-IAM-006 · Danh sách ủy quyền (lọc theo người ủy quyền/được ủy quyền)");

        group.MapPost("/", async (CreateDelegationRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateDelegationCommand(body.FromUserId, body.ToUserId, body.ScopeType,
                    body.EffectiveFrom, body.EffectiveTo), ct))
                .ToCreated(http, d => $"{ModuleExtensions.ApiPrefix}/Delegation/{d.Id}"))
            .WithSummary("FR-IAM-006 · Ủy quyền xử lý có thời hạn (Scope_Type: All hoặc loại hồ sơ)");

        group.MapPost("/{id:guid}/Revoke", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new RevokeDelegationCommand(id, v), ct))
            .WithSummary("FR-IAM-006 · Thu hồi ủy quyền trước hạn (If-Match) – không xóa");
    }

    private static void MapMe(IEndpointRouteBuilder api)
    {
        var me = api.MapResource("Me", "IAM");
        me.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetCurrentUserQuery(), ct)).ToOk(http))
            .WithSummary("Người dùng hiện tại và danh sách quyền");
        me.MapPut("/Language", async (SetMyLanguageRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SetMyLanguageCommand(body.Language), ct)).ToOk(http))
            .WithSummary("Đổi ngôn ngữ giao diện của tài khoản hiện tại (vi | en)");
        me.MapPut("/Theme", async (SetMyThemeRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SetMyThemeCommand(body.Theme), ct)).ToOk(http))
            .WithSummary("Đổi chế độ giao diện của tài khoản hiện tại (light | dark | system)");
        me.MapGet("/Dashboard", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetMyDashboardQuery(), ct)).ToOk(http))
            .WithSummary("Trang tổng quan: ô thống kê theo quyền và phạm vi của người dùng hiện tại");
    }

    private static void MapUsers(IEndpointRouteBuilder api)
    {
        var group = api.MapResource("User", "IAM");

        group.MapGet("/", async ([AsParameters] UserListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListUsersQuery(p.ToPageRequest(), p.Search, p.Status, p.Type), ct)).ToOk(http))
            .WithSummary("API-IAM-01 · Danh sách tài khoản");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetUserQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-IAM-03 · Chi tiết tài khoản");

        group.MapPost("/", async (SaveUserRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateUserCommand(body.LoginName, body.Type, body.EmployeeId, body.IdentitySubject), ct))
                .ToCreated(http, u => $"{ModuleExtensions.ApiPrefix}/User/{u.Id}"))
            .WithSummary("API-IAM-02 · Tạo tài khoản");

        group.MapGet("/Account/Employee_Lookup", async ([FromQuery(Name = "Search")] string? search, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new LookupAccountEmployeesQuery(search), ct)).ToOk(http))
            .WithSummary("Tra cứu nhân viên (mã + họ tên) cho người tạo tài khoản – cần IAM.User.Create, không cần quyền xem hồ sơ nhân viên");

        group.MapPost("/Account", async (CreateUserAccountRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store"; // mật khẩu sinh tự động chỉ hiện một lần
                return (await sender.Send(new CreateUserAccountCommand(body.LoginName, body.EmployeeId, body.PasswordMode, body.Password), ct)).ToOk(http);
            })
            .WithSummary("Tạo tài khoản nhân viên kèm mật khẩu ban đầu (sinh tự động hoặc tự nhập; buộc đổi ở lần đăng nhập đầu)");

        group.MapPatch("/{id:guid}", (Guid id, SaveUserRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateUserCommand(id, v, body.LoginName, body.Type, body.EmployeeId,
                    body.IdentitySubject), ct))
            .WithSummary("API-IAM-04 · Cập nhật tài khoản (If-Match)");

        group.MapPost("/{id:guid}/Lock", (Guid id, LockUserRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new LockUserCommand(id, v, body.Reason), ct))
            .WithSummary("FR-IAM-007 · Khóa tài khoản và thu hồi phiên (If-Match)");

        group.MapPost("/{id:guid}/Unlock", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UnlockUserCommand(id, v), ct))
            .WithSummary("Mở khóa tài khoản (If-Match)");

        group.MapPost("/{id:guid}/Temporary_Password", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store"; // mật khẩu tạm chỉ hiện một lần, không lưu đệm
                return (await sender.Send(new IssueTemporaryPasswordCommand(id), ct)).ToOk(http);
            })
            .WithSummary("KT-01 · Cấp mật khẩu tạm (trả về một lần; người dùng buộc đổi ở lần đăng nhập kế tiếp)");

        group.MapGet("/{id:guid}/Roles", async (Guid id, [FromQuery(Name = "Include_Ended")] bool? includeEnded,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListUserRolesQuery(id, includeEnded ?? false), ct)).ToOk(http))
            .WithSummary("Vai trò của tài khoản");

        group.MapGet("/{id:guid}/Effective_Permissions", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEffectivePermissionsQuery(id), ct)).ToOk(http))
            .WithSummary("Quyền hiệu lực: người dùng làm được gì, phạm vi thực (sau chính sách giới hạn), từ vai trò nào");

        group.MapPost("/{id:guid}/Roles", async (Guid id, AssignUserRoleRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AssignUserRoleCommand(id, body.RoleId, body.ScopeType, body.ScopeId, body.EffectiveFrom,
                    body.EffectiveTo), ct))
                .ToCreated(http, ur => $"{ModuleExtensions.ApiPrefix}/User/{id}/Roles/{ur.Id}"))
            .WithSummary("Gán vai trò có phạm vi và thời hạn");

        group.MapPost("/{id:guid}/Roles/{userRoleId:guid}/End", (Guid id, Guid userRoleId, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new EndUserRoleCommand(id, userRoleId, v), ct))
            .WithSummary("Kết thúc hiệu lực vai trò (If-Match)");
    }

    private static void MapRoles(IEndpointRouteBuilder api)
    {
        var group = api.MapResource("Role", "IAM");

        group.MapGet("/", async ([AsParameters] RoleListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListRolesQuery(p.ToPageRequest(), p.Search, p.Status), ct)).ToOk(http))
            .WithSummary("Danh sách vai trò");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetRoleQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("Chi tiết vai trò kèm quyền");

        group.MapPost("/", async (SaveRoleRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateRoleCommand(body.Code, body.Name), ct))
                .ToCreated(http, r => $"{ModuleExtensions.ApiPrefix}/Role/{r.Id}"))
            .WithSummary("Tạo vai trò");

        group.MapPatch("/{id:guid}", (Guid id, SaveRoleRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateRoleCommand(id, v, body.Code, body.Name), ct))
            .WithSummary("Cập nhật vai trò (If-Match)");

        group.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeRoleStatusCommand(id, v, RoleStatus.Inactive), ct))
            .WithSummary("Ngừng sử dụng vai trò (If-Match)");

        group.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeRoleStatusCommand(id, v, RoleStatus.Active), ct))
            .WithSummary("Kích hoạt lại vai trò (If-Match)");

        group.MapPut("/{id:guid}/Permissions", async (Guid id, SetRolePermissionsRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SetRolePermissionsCommand(id, body.Permissions), ct)).ToOkWithETag(http))
            .WithSummary("Thay danh sách quyền của vai trò");
    }

    private static void MapPermissions(IEndpointRouteBuilder api)
    {
        api.MapResource("Permission", "IAM")
            .MapGet("/", async ([FromQuery(Name = "Resource")] string? resource, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPermissionsQuery(resource), ct)).ToOk(http))
            .WithSummary("Danh mục quyền: tên, mô tả tiếng Việt, nhãn nhạy cảm / chỉ toàn công ty / không còn dùng");
        var templates = api.MapResource("Role_Template", "IAM");
        templates.MapPost("/Create_Standard_Roles", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateStandardRolesCommand(), ct)).ToOk(http))
            .WithSummary("Tạo bộ vai trò chuẩn theo ma trận sổ 06 (bỏ qua mã đã có; không gồm quyền nhạy cảm)");
        templates
            .MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListRoleTemplatesQuery(), ct)).ToOk(http))
            .WithSummary("Mẫu vai trò theo ma trận sổ 06 (gợi ý – cần chủ nghiệp vụ xác nhận)");
    }
}

internal sealed class UserListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public UserStatus? Status { get; set; }

    [FromQuery(Name = "Type")]
    public UserType? Type { get; set; }
}

internal sealed class RoleListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public RoleStatus? Status { get; set; }
}
