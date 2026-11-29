using System.Collections.Concurrent;
using Ems.BuildingBlocks.Application.Persistence;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Security.Application.Services;

/// <summary>Cấu hình "Security:PermissionCacheSeconds" – giữ quyền đã giải theo người dùng (0 = luôn đọc lại CSDL).</summary>
public sealed class PermissionCacheOptions
{
    public const string SectionName = "Security";

    /// <summary>Mặc định 60 giây (chốt 2026-11-29).</summary>
    public int PermissionCacheSeconds { get; set; } = 60;
}

/// <summary>
/// Bộ nhớ tạm quyền đã giải (chốt 2026-11-29): giữ theo (công ty, người dùng) tối đa 60 giây. Xóa NGAY cho cả công ty khi lưu thay đổi ở bảng
/// ảnh hưởng quyền (tài khoản, vai trò, quyền của vai trò, gán vai trò, phân công nhân sự) – qua <see cref="IEntityChangeListener"/>, nên mọi đường đổi
/// (màn hình, công cụ vượt quyền, nhập tệp, Worker cùng tiến trình) đều áp dụng ở lần gọi kế tiếp. Tiến trình khác (nhiều máy chủ API) trễ tối đa 60 giây.
/// Khóa tài khoản / thu hồi phiên luôn có hiệu lực ngay vì kiểm tra phiên không dùng bộ nhớ tạm.
/// </summary>
internal sealed class PermissionCache(IServiceProvider services) : IEntityChangeListener
{
    /// <summary>Bảng ảnh hưởng tới quyền hiệu lực (GrantResolver đọc các bảng này; phân công → phạm vi "Tối đa trong đơn vị").</summary>
    private static readonly HashSet<string> Sources = new(StringComparer.Ordinal)
    {
        "User", "UserRole", "Role", "RolePermission", "Permission", "EmployeeAssignment",
    };

    private readonly ConcurrentDictionary<Guid, long> _versions = new();
    private readonly Lazy<IMemoryCache?> _cache = new(() => services.GetService<IMemoryCache>());

    private TimeSpan? Lifetime
    {
        get
        {
            var seconds = services.GetService<IOptions<PermissionCacheOptions>>()?.Value.PermissionCacheSeconds ?? 0;
            return seconds > 0 && _cache.Value is not null ? TimeSpan.FromSeconds(seconds) : null;
        }
    }

    /// <summary>Số lần phải đọc lại CSDL (cho test).</summary>
    internal int Loads;

    public async Task<T> GetOrLoadAsync<T>(Guid companyId, Guid userId, Func<Task<T>> load)
    {
        if (Lifetime is not { } lifetime)
        {
            Interlocked.Increment(ref Loads);
            return await load();
        }
        var key = $"perm:{companyId:N}:{userId:N}:{_versions.GetValueOrDefault(companyId)}";
        var cache = _cache.Value!;
        if (cache.TryGetValue(key, out T? cached) && cached is not null) return cached;
        Interlocked.Increment(ref Loads);
        var value = await load();
        cache.Set(key, value, lifetime);
        return value;
    }

    public void OnSaved(IReadOnlyCollection<EntityChange> changes)
    {
        foreach (var company in changes.Where(c => Sources.Contains(c.EntityName)).Select(c => c.CompanyId).Distinct())
            _versions.AddOrUpdate(company, 1, (_, v) => v + 1);
    }
}
