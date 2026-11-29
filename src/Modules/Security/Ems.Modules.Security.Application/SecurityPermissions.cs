using Ems.BuildingBlocks.Application.Security;

namespace Ems.Modules.Security.Application;

/// <summary>Mã quyền của IAM (vai trò "Quản trị hệ thống").</summary>
public static class SecurityPermissions
{
    public static class User
    {
        [PermissionInfo("Xem tài khoản", "Mở danh sách và chi tiết tài khoản người dùng, quyền hiệu lực của người dùng.")]
        public const string Read = "IAM.User.Read";
        [PermissionInfo("Tạo tài khoản", "Tạo tài khoản người dùng.")]
        public const string Create = "IAM.User.Create";
        [PermissionInfo("Sửa tài khoản", "Sửa tên đăng nhập, loại tài khoản, nhân viên gắn với tài khoản.")]
        public const string Update = "IAM.User.Update";
        [PermissionInfo("Khóa / mở khóa tài khoản", "Khóa hoặc mở khóa tài khoản người dùng.", Sensitive = true)]
        public const string Lock = "IAM.User.Lock";
        [PermissionInfo("Cấp mật khẩu tạm", "Sinh mật khẩu tạm cho tài khoản (người dùng buộc đổi ở lần đăng nhập kế tiếp) – KT-01.", Sensitive = true)]
        public const string ResetPassword = "IAM.User.ResetPassword";
    }

    public static class Role
    {
        [PermissionInfo("Xem vai trò", "Mở danh sách vai trò và tập quyền của vai trò.")]
        public const string Read = "IAM.Role.Read";
        [PermissionInfo("Tạo vai trò", "Tạo vai trò mới.", Sensitive = true)]
        public const string Create = "IAM.Role.Create";
        [PermissionInfo("Sửa vai trò và tập quyền", "Sửa vai trò, đổi tập quyền và chính sách phạm vi của vai trò.", Sensitive = true)]
        public const string Update = "IAM.Role.Update";
    }

    public static class UserRole
    {
        [PermissionInfo("Xem phân quyền người dùng", "Xem các vai trò đã gán cho người dùng, phạm vi và thời hạn.")]
        public const string Read = "IAM.UserRole.Read";
        [PermissionInfo("Gán vai trò cho người dùng", "Gán hoặc kết thúc vai trò của người dùng kèm phạm vi dữ liệu.", Sensitive = true)]
        public const string Assign = "IAM.UserRole.Assign";
    }

    public static class Permission
    {
        [PermissionInfo("Xem danh mục quyền", "Xem danh mục quyền của hệ thống (cần khi cấu hình vai trò).")]
        public const string Read = "IAM.Permission.Read";
    }

    /// <summary>FR-IAM-006 – chủ nghiệp vụ "Quản trị hệ thống".</summary>
    public static class Delegation
    {
        [PermissionInfo("Xem ủy quyền", "Xem các ủy quyền duyệt đang có.")]
        public const string Read = "IAM.Delegation.Read";
        [PermissionInfo("Quản lý ủy quyền", "Tạo và thu hồi ủy quyền duyệt từ người này sang người khác.", Sensitive = true)]
        public const string Manage = "IAM.Delegation.Manage";
    }
}

internal sealed class SecurityPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        new[]
        {
            SecurityPermissions.User.Read, SecurityPermissions.User.Create, SecurityPermissions.User.Update, SecurityPermissions.User.Lock,
            SecurityPermissions.User.ResetPassword,
            SecurityPermissions.Role.Read, SecurityPermissions.Role.Create, SecurityPermissions.Role.Update,
            SecurityPermissions.UserRole.Read, SecurityPermissions.UserRole.Assign,
            SecurityPermissions.Permission.Read,
            SecurityPermissions.Delegation.Read, SecurityPermissions.Delegation.Manage,
        }.Select(code => PermissionDefinition.FromCode(code));
}
