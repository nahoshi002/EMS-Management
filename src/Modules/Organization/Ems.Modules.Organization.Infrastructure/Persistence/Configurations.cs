using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Organization.Domain.Branches;
using Ems.Modules.Organization.Domain.Companies;
using Ems.Modules.Organization.Domain.Departments;
using Ems.Modules.Organization.Domain.Positions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Organization.Infrastructure.Persistence;

// Tên bảng/cột sinh theo EmsNamingConvention (sổ 06); ở đây chỉ khai báo độ dài, khóa, index, quan hệ.
// Khi ModelGen hoàn thành, phần lặp lại chuyển sang thư mục Generated/.

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TimeZone).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Status).HasStatusColumn();
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.Property(x => x.Status).HasStatusColumn();
        builder.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        builder.HasCompanyUniqueIndex(nameof(Branch.Code));
    }
}

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Ignore(x => x.Period);
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasStatusColumn();
        // Tham chiếu sang HR: không FK trong context này, tên cột khai báo tường minh.
        builder.Property(x => x.ManagerEmployeeId).HasColumnName("Manager_Employee_ID");

        builder.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        builder.HasCompanyScopedReference<Department, Branch>(nameof(Department.BranchId));
        builder.HasCompanyScopedReference<Department, Department>(nameof(Department.ParentDepartmentId));
        builder.HasCompanyUniqueIndex(nameof(Department.Code));
    }
}

internal sealed class PositionConfiguration : IEntityTypeConfiguration<Position>
{
    public void Configure(EntityTypeBuilder<Position> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasStatusColumn();

        builder.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.NoAction);
        builder.HasCompanyScopedReference<Position, Department>(nameof(Position.DepartmentId));
        builder.HasCompanyUniqueIndex(nameof(Position.Code));
    }
}
