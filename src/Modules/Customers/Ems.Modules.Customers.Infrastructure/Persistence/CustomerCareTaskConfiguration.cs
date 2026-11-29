using Ems.Modules.Customers.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Customers.Infrastructure.Persistence;

internal sealed partial class CustomerCareTaskConfiguration
{
    // Việc chăm sóc đến hạn / quá hạn (trang chủ, danh sách) – tối ưu 2026-11-29.
    partial void ConfigureCustom(EntityTypeBuilder<CustomerCareTask> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.Status, x.DueAt });
}
