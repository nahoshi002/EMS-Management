using System.Diagnostics;
using System.Text.Json;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Infrastructure.Security;

/// <summary>Người gọi mặc định cho Worker và công cụ: chưa xác thực, không thấy dữ liệu theo công ty.</summary>
public sealed class AnonymousCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => false;
    public Guid UserId => Guid.Empty;
    public Guid CompanyId => Guid.Empty;
    public string? LoginName => null;
}

/// <summary>
/// Người gọi trong Worker: mỗi việc Outbox chạy trong scope riêng với công ty và người phát sinh sự kiện,
/// để bộ lọc Company_ID và dấu vết Created/Updated_By đúng như lúc nghiệp vụ xảy ra.
/// </summary>
public sealed class BackgroundCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => CompanyId != Guid.Empty;
    public Guid UserId { get; private set; }
    public Guid CompanyId { get; private set; }
    public string? LoginName => "system";

    public void RunAs(Guid companyId, Guid? userId)
    {
        CompanyId = companyId;
        UserId = userId ?? Guid.Empty;
    }
}

/// <summary>Mã tương quan theo Activity hiện tại, cố định trong một scope.</summary>
public sealed class DefaultCorrelationContext : ICorrelationContext
{
    private string? _id;

    public string CorrelationId => _id ??= Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
}

/// <summary>Ghi Audit_Log "Access_Denied" bằng context riêng để không lẫn với transaction nghiệp vụ (AC12).</summary>
public sealed class AccessDeniedRecorder(
    SharedDbContext db,
    ICurrentUser currentUser,
    ICorrelationContext correlation,
    TimeProvider clock,
    ILogger<AccessDeniedRecorder> logger) : IAccessDeniedRecorder
{
    public async Task RecordAsync(string resource, string permissionCode, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("Từ chối truy cập {Resource} – thiếu quyền {Permission} – người dùng {UserId}",
            resource, permissionCode, currentUser.UserId);

        if (!currentUser.IsAuthenticated) return;

        try
        {
            db.AuditLogs.Add(AuditLog.Create(
                currentUser.CompanyId, currentUser.UserId, resource, null, "Access_Denied",
                JsonSerializer.Serialize(new { permission = permissionCode }),
                correlation.CorrelationId, clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Không để lỗi ghi nhật ký che mất phản hồi 403.
            logger.LogError(ex, "Không ghi được Audit_Log cho lượt từ chối truy cập.");
        }
    }
}
