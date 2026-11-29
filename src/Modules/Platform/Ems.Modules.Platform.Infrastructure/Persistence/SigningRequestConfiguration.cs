using Ems.Modules.Platform.Domain;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Platform.Infrastructure.Persistence;

internal sealed partial class SigningRequestConfiguration
{
    // Worker ký số hỏi mỗi 3 giây yêu cầu đang chờ / quá hạn của mọi công ty (bỏ qua bộ lọc công ty) – tối ưu 2026-11-29.
    partial void ConfigureCustom(EntityTypeBuilder<SigningRequest> builder) =>
        builder.HasIndex(x => new { x.Status, x.ExpiresAt, x.CreatedAt });
}
