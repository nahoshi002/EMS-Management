using Ems.Modules.Platform.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Platform.Infrastructure.Persistence;

internal sealed partial class WorkflowPolicyConfiguration
{
    /// <summary>Mỗi loại hồ sơ một dòng chế độ trong công ty.</summary>
    partial void ConfigureCustom(EntityTypeBuilder<WorkflowPolicy> builder) => builder.HasIndex(x => new { x.CompanyId, x.ResourceType }).IsUnique();
}
