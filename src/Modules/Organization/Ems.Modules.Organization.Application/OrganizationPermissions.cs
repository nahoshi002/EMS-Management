using Ems.BuildingBlocks.Application.Security;

namespace Ems.Modules.Organization.Application;

/// <summary>Mã quyền của ORG (vai trò "Quản trị tổ chức" theo sổ 06 – ma trận cấp quyền do chủ nghiệp vụ duyệt).</summary>
public static class OrganizationPermissions
{
    public static class Company
    {
        public const string Update = "ORG.Company.Update";
    }

    public static class Branch
    {
        public const string Read = "ORG.Branch.Read";
        public const string Create = "ORG.Branch.Create";
        public const string Update = "ORG.Branch.Update";
    }

    public static class Department
    {
        public const string Read = "ORG.Department.Read";
        public const string Create = "ORG.Department.Create";
        public const string Update = "ORG.Department.Update";

        /// <summary>API-ORG-05: trình phương án thành lập (FR-ORG-005). Duyệt do người được giao trong SYS Workflow quyết.</summary>
        public const string Submit = "ORG.Department.Submit";

        /// <summary>API-ORG-06 báo cáo tổ chức (LEAD "Báo cáo"). Số người còn theo phạm vi HR.Employee.Read.</summary>
        public const string Report = "ORG.Department.Report";
    }

    public static class Position
    {
        public const string Read = "ORG.Position.Read";
        public const string Create = "ORG.Position.Create";
        public const string Update = "ORG.Position.Update";
    }
}

internal sealed class OrganizationPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        new[]
        {
            OrganizationPermissions.Company.Update,
            OrganizationPermissions.Branch.Read, OrganizationPermissions.Branch.Create, OrganizationPermissions.Branch.Update,
            OrganizationPermissions.Department.Read, OrganizationPermissions.Department.Create, OrganizationPermissions.Department.Update,
            OrganizationPermissions.Department.Submit, OrganizationPermissions.Department.Report,
            OrganizationPermissions.Position.Read, OrganizationPermissions.Position.Create, OrganizationPermissions.Position.Update,
        }.Select(code => PermissionDefinition.FromCode(code));
}
