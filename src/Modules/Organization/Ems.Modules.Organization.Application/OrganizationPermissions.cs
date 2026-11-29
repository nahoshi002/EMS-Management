using Ems.BuildingBlocks.Application.Security;

namespace Ems.Modules.Organization.Application;

/// <summary>Mã quyền của ORG (vai trò "Quản trị tổ chức" theo sổ 06 – ma trận cấp quyền do chủ nghiệp vụ duyệt).</summary>
public static class OrganizationPermissions
{
    public static class Company
    {
        [PermissionInfo("Sửa thông tin công ty", "Sửa thông tin của công ty đang đăng nhập.")]
        public const string Update = "ORG.Company.Update";
    }

    public static class Branch
    {
        [PermissionInfo("Xem chi nhánh", "Mở danh sách và chi tiết chi nhánh.")]
        public const string Read = "ORG.Branch.Read";
        [PermissionInfo("Tạo chi nhánh", "Tạo chi nhánh mới.")]
        public const string Create = "ORG.Branch.Create";
        [PermissionInfo("Sửa chi nhánh", "Sửa và đổi trạng thái chi nhánh.")]
        public const string Update = "ORG.Branch.Update";
    }

    public static class Department
    {
        [PermissionInfo("Xem đơn vị", "Mở danh sách, cây đơn vị và chi tiết đơn vị.")]
        public const string Read = "ORG.Department.Read";
        [PermissionInfo("Tạo đơn vị", "Tạo đơn vị (khoa/phòng) nháp.")]
        public const string Create = "ORG.Department.Create";
        [PermissionInfo("Sửa đơn vị", "Sửa và đổi trạng thái đơn vị.")]
        public const string Update = "ORG.Department.Update";

        /// <summary>API-ORG-05: trình phương án thành lập (FR-ORG-005). Duyệt do người được giao trong SYS Workflow quyết.</summary>
        [PermissionInfo("Trình duyệt đơn vị", "Trình đơn vị nháp vào quy trình duyệt.")]
        public const string Submit = "ORG.Department.Submit";

        /// <summary>API-ORG-06 báo cáo tổ chức (LEAD "Báo cáo"). Số người còn theo phạm vi HR.Employee.Read.</summary>
        [PermissionInfo("Xem báo cáo cơ cấu tổ chức", "Báo cáo cơ cấu đơn vị, vị trí, định biên.")]
        public const string Report = "ORG.Department.Report";
    }

    public static class Position
    {
        [PermissionInfo("Xem vị trí công việc", "Mở danh sách và chi tiết vị trí công việc.")]
        public const string Read = "ORG.Position.Read";
        [PermissionInfo("Tạo vị trí công việc", "Tạo vị trí công việc trong đơn vị.")]
        public const string Create = "ORG.Position.Create";
        [PermissionInfo("Sửa vị trí công việc", "Sửa và đổi trạng thái vị trí công việc.")]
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
