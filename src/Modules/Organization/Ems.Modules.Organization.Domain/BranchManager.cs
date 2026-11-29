using Ems.SharedKernel.Domain;

namespace Ems.Modules.Organization.Domain;

/// <summary>
/// [Organization].[Branch_Manager] – người phụ trách chi nhánh (bảng mở rộng, chốt 2026-11-28): nguồn người duyệt cấp "Trưởng chi nhánh".
/// Một dòng cho mỗi chi nhánh; bỏ người phụ trách = để trống (không xóa – BR-DATA-03).
/// </summary>
public sealed partial class BranchManager
{
    public static BranchManager Create(Guid companyId, Guid branchId, Guid? employeeId) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        BranchId = Guard.Required(branchId, "branchId"),
        EmployeeId = employeeId,
    };

    public void Assign(Guid? employeeId) => EmployeeId = employeeId;
}
