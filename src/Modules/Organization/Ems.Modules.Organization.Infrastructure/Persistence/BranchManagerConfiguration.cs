using Ems.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Organization.Infrastructure.Persistence;

internal sealed partial class BranchManagerConfiguration
{
    /// <summary>Mỗi chi nhánh tối đa một dòng người phụ trách.</summary>
    partial void ConfigureCustom(EntityTypeBuilder<BranchManager> builder) => builder.HasIndex(x => x.BranchId).IsUnique();
}
