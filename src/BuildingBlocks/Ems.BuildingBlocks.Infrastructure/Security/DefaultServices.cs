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
    public bool IsBackground => true;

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
    public Task RecordAsync(string resource, string permissionCode, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("Từ chối truy cập {Resource} – thiếu quyền {Permission} – người dùng {UserId}",
            resource, permissionCode, currentUser.UserId);
        return WriteAsync(resource, null, JsonSerializer.Serialize(new { permission = permissionCode }), cancellationToken);
    }

    /// <summary>LN-C17: hồ sơ ngoài phạm vi (API trả 404) – ghi mã hồ sơ và lý do Out_Of_Scope.</summary>
    public Task RecordOutOfScopeAsync(string resource, Guid resourceId, string permissionCode, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("Từ chối truy cập {Resource} {ResourceId} – ngoài phạm vi quyền {Permission} – người dùng {UserId}",
            resource, resourceId, permissionCode, currentUser.UserId);
        return WriteAsync(resource, resourceId, JsonSerializer.Serialize(new { permission = permissionCode, reason = "Out_Of_Scope" }), cancellationToken);
    }

    private async Task WriteAsync(string resource, Guid? resourceId, string details, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) return;

        try
        {
            db.AuditLogs.Add(AuditLog.Create(
                currentUser.CompanyId, currentUser.UserId, resource, resourceId, "Access_Denied",
                details,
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
