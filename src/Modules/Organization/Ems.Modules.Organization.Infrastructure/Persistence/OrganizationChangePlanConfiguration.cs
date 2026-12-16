using Ems.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Organization.Infrastructure.Persistence;

internal sealed partial class OrganizationChangePlanConfiguration
{
    /// <summary>C4: Worker tìm phương án đã duyệt tới ngày hiệu lực; màn hình đơn vị tra phương án theo đơn vị.</summary>
    partial void ConfigureCustom(EntityTypeBuilder<OrganizationChangePlan> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.Status, x.EffectiveDate });
}
