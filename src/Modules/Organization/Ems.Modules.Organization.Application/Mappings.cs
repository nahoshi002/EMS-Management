using System.Linq.Expressions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain.Branches;
using Ems.Modules.Organization.Domain.Companies;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Organization.Domain.Positions;

namespace Ems.Modules.Organization.Application;

/// <summary>Biểu thức chiếu entity → DTO: dùng cho cả truy vấn EF (Select) và đối tượng đã tải (ToDto).</summary>
internal static class Mappings
{
    public static readonly Expression<Func<Company, CompanyDto>> CompanyProjection = c => new CompanyDto(
        c.Id, c.Code, c.Name, c.TimeZone, c.Status.ToString(), c.CreatedAt, c.UpdatedAt, Convert.ToBase64String(c.RowVersion));

    public static readonly Expression<Func<Branch, BranchDto>> BranchProjection = b => new BranchDto(
        b.Id, b.Code, b.Name, b.Address, b.Status.ToString(), b.CreatedAt, b.UpdatedAt, Convert.ToBase64String(b.RowVersion));

    public static readonly Expression<Func<Department, DepartmentDto>> DepartmentProjection = d => new DepartmentDto(
        d.Id, d.Code, d.Name, d.BranchId, d.ParentDepartmentId, d.EffectiveFrom, d.EffectiveTo, d.ManagerEmployeeId,
        d.Status.ToString(), d.CreatedAt, d.UpdatedAt, Convert.ToBase64String(d.RowVersion));

    public static readonly Expression<Func<Position, PositionDto>> PositionProjection = p => new PositionDto(
        p.Id, p.DepartmentId, p.Code, p.Name, p.Headcount, p.Description, p.Status.ToString(),
        p.CreatedAt, p.UpdatedAt, Convert.ToBase64String(p.RowVersion));

    private static readonly Func<Company, CompanyDto> CompanyCompiled = CompanyProjection.Compile();
    private static readonly Func<Branch, BranchDto> BranchCompiled = BranchProjection.Compile();
    private static readonly Func<Department, DepartmentDto> DepartmentCompiled = DepartmentProjection.Compile();
    private static readonly Func<Position, PositionDto> PositionCompiled = PositionProjection.Compile();

    public static CompanyDto ToDto(this Company company) => CompanyCompiled(company);
    public static BranchDto ToDto(this Branch branch) => BranchCompiled(branch);
    public static DepartmentDto ToDto(this Department department) => DepartmentCompiled(department);
    public static PositionDto ToDto(this Position position) => PositionCompiled(position);
}
