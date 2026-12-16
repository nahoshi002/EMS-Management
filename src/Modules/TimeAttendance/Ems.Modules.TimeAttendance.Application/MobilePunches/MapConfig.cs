using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.SharedKernel.Results;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Application.MobilePunches;

/// <summary>
/// Cấu hình "Maps:Google" (quyết định 2026-11-23: Google Maps cho vùng chấm công trên web và app). ApiKey là khóa trình duyệt Maps JavaScript API –
/// buộc phải gửi tới trình duyệt nên không phải bí mật; an toàn nhờ giới hạn theo tên miền trên Google Cloud. Sửa ở Quản trị → Cấu hình hệ thống.
/// </summary>
public sealed class MapsOptions
{
    public const string SectionName = "Maps:Google";

    public string? ApiKey { get; set; }

    public string? MapId { get; set; }
}

/// <summary><paramref name="GoogleApiKey"/> trống = chưa bật bản đồ (màn hình dùng ô nhập tọa độ / liên kết như cũ).</summary>
public sealed record MapConfigDto(string? GoogleApiKey, string? MapId)
{
    /// <summary>Cho phép chấm công ngoài vùng (chờ duyệt)? Tắt (mặc định từ 2026-12-11) = app báo trước là ngoài vùng sẽ bị từ chối.</summary>
    public bool AllowOutsideZone { get; init; }
}

/// <summary>Cấu hình bản đồ cho web/app – mọi tài khoản đã đăng nhập (khóa trình duyệt, không phải dữ liệu nghiệp vụ).</summary>
[AllowAuthenticated]
public sealed record GetMapConfigQuery : IQuery<MapConfigDto>;

internal sealed class MapConfigHandler(IOptions<MapsOptions> options, FacePunchConfig punchConfig) : IQueryHandler<GetMapConfigQuery, MapConfigDto>
{
    public Task<Result<MapConfigDto>> Handle(GetMapConfigQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(new MapConfigDto(string.IsNullOrWhiteSpace(options.Value.ApiKey) ? null : options.Value.ApiKey.Trim(),
            string.IsNullOrWhiteSpace(options.Value.MapId) ? null : options.Value.MapId.Trim()) { AllowOutsideZone = punchConfig.AllowOutsideZone }));
}
