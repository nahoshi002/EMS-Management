using Ems.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Organization.Infrastructure.Persistence;

internal sealed partial class PositionLeadershipConfiguration
{
    /// <summary>Mỗi chức danh tối đa một dòng vai trò lãnh đạo.</summary>
    partial void ConfigureCustom(EntityTypeBuilder<PositionLeadership> builder) => builder.HasIndex(x => x.PositionId).IsUnique();
}
