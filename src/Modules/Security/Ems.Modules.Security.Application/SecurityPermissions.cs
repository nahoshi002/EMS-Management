using Ems.BuildingBlocks.Application.Security;

namespace Ems.Modules.Security.Application;

/// <summary>Mã quyền của IAM (vai trò "Quản trị hệ thống").</summary>
public static class SecurityPermissions
{
    public static class User
    {
        public const string Read = "IAM.User.Read";
        public const string Create = "IAM.User.Create";
        public const string Update = "IAM.User.Update";
        public const string Lock = "IAM.User.Lock";
    }

    public static class Role
    {
        public const string Read = "IAM.Role.Read";
        public const string Create = "IAM.Role.Create";
        public const string Update = "IAM.Role.Update";
    }

    public static class UserRole
    {
        public const string Read = "IAM.UserRole.Read";
        public const string Assign = "IAM.UserRole.Assign";
    }

    public static class Permission
    {
        public const string Read = "IAM.Permission.Read";
    }

    /// <summary>FR-IAM-006 – chủ nghiệp vụ "Quản trị hệ thống".</summary>
    public static class Delegation
    {
        public const string Read = "IAM.Delegation.Read";
        public const string Manage = "IAM.Delegation.Manage";
    }
}

internal sealed class SecurityPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        new[]
        {
            SecurityPermissions.User.Read, SecurityPermissions.User.Create, SecurityPermissions.User.Update, SecurityPermissions.User.Lock,
            SecurityPermissions.Role.Read, SecurityPermissions.Role.Create, SecurityPermissions.Role.Update,
            SecurityPermissions.UserRole.Read, SecurityPermissions.UserRole.Assign,
            SecurityPermissions.Permission.Read,
            SecurityPermissions.Delegation.Read, SecurityPermissions.Delegation.Manage,
        }.Select(code => PermissionDefinition.FromCode(code));
}
