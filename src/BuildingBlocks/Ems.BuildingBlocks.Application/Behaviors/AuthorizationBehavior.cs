using System.Reflection;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.SharedKernel.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ems.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Kiểm tra quyền ở đầu mọi use case (AC12, FR-IAM-003, BR-IAM-01, NFR-SEC-001):
/// chưa đăng nhập → 401; yêu cầu không khai báo quyền hoặc thiếu quyền → 403 và ghi nhật ký.
/// Phạm vi công ty được bảo đảm thêm bởi bộ lọc toàn cục trong DbContext.
/// LN-C17: use case trả 404 mà hồ sơ có thật trong công ty (ngoài phạm vi quyền) → vẫn 404, ghi một dòng "Access_Denied" (lý do Out_Of_Scope).
/// </summary>
public sealed class AuthorizationBehavior<TRequest, TResponse>(
    ICurrentUser currentUser,
    IPermissionService permissionService,
    IAccessDeniedRecorder accessDeniedRecorder,
    IScopeDenials scopeDenials,
    IRecordExistence? recordExistence = null,
    ILogger<AuthorizationBehavior<TRequest, TResponse>>? logger = null)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : Result
{
    private static readonly string[] RequiredPermissions = typeof(TRequest)
        .GetCustomAttributes<RequirePermissionAttribute>(inherit: true)
        .Select(a => a.PermissionCode)
        .ToArray();

    private static readonly bool AllowAnyAuthenticated = typeof(TRequest).IsDefined(typeof(AllowAuthenticatedAttribute), inherit: true);

    /// <summary>Use case của cổng khách hàng/đối tác (quyền "&lt;MÃ&gt;.Portal.*") – người dùng bên ngoài, không kiểm chung LN-C17.</summary>
    private static readonly bool PortalOnly = RequiredPermissions.Length > 0
                                              && RequiredPermissions.All(p => p.Contains(".Portal.", StringComparison.Ordinal));

    private ILogger Logger => logger ?? (ILogger)NullLogger.Instance;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) return ResultFactory.Failure<TResponse>(CommonErrors.Unauthenticated);

        if (RequiredPermissions.Length == 0)
        {
            if (!AllowAnyAuthenticated)
            {
                // Mặc định từ chối khi yêu cầu chưa khai báo quyền (BR-IAM-01).
                await accessDeniedRecorder.RecordAsync(typeof(TRequest).Name, "<chưa khai báo>", cancellationToken);
                return ResultFactory.Failure<TResponse>(CommonErrors.Forbidden);
            }
        }
        else
        {
            foreach (var permission in RequiredPermissions)
            {
                if (await permissionService.HasPermissionAsync(permission, cancellationToken)) continue;

                await accessDeniedRecorder.RecordAsync(typeof(TRequest).Name, permission, cancellationToken);
                return ResultFactory.Failure<TResponse>(CommonErrors.Forbidden);
            }
        }

        var response = await next();
        if (response.IsFailure && response.Error.Type == ErrorType.NotFound) await NoteOutOfScopeAsync(request, response.Error, cancellationToken);
        return response;
    }

    /// <summary>
    /// LN-C17 (AC12): hồ sơ có thật nhưng ngoài phạm vi → vẫn 404, ghi "Access_Denied" tối đa một lần cho yêu cầu (scope).
    /// 1) Phân hệ đã báo qua <see cref="IScopeDenials"/> (DOC, EML) → ghi đúng hồ sơ đó.
    /// 2) Không có báo cáo → kiểm chung: loại tài nguyên từ lỗi 404 (<see cref="Error.ResourceType"/>), mã hồ sơ từ yêu cầu (<see cref="RequestResourceId"/>),
    ///    hồ sơ tồn tại trong công ty (bỏ qua phạm vi) qua <see cref="IRecordExistence"/>. Mã không tồn tại → không ghi. Lỗi khi kiểm không đổi phản hồi.
    /// </summary>
    private async Task NoteOutOfScopeAsync(TRequest request, Error error, CancellationToken cancellationToken)
    {
        var permissions = string.Join(",", RequiredPermissions);
        if (scopeDenials.TakeUnrecorded() is { } denied)
        {
            await accessDeniedRecorder.RecordOutOfScopeAsync(denied.ResourceType, denied.ResourceId, permissions, cancellationToken);
            return;
        }

        // Chỉ người dùng nội bộ đã đăng nhập (không phải tác vụ nền "system", không phải cổng khách hàng).
        if (recordExistence is null || scopeDenials.Recorded || PortalOnly || currentUser.IsBackground || currentUser.UserId == Guid.Empty || currentUser.CompanyId == Guid.Empty) return;
        if (RecordTables.Resolve(error.ResourceType) is not { } table) return;
        if (RequestResourceId.Find(request, table) is not { } id) return;

        bool? exists;
        try
        {
            exists = await recordExistence.ExistsInCompanyAsync(table, id, currentUser.CompanyId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(ex, "LN-C17: không kiểm được hồ sơ {Resource} {ResourceId} có thật hay không – bỏ qua ghi nhật ký ngoài phạm vi.",
                table.Table, id);
            return;
        }

        if (exists == true && scopeDenials.TryMarkRecorded())
            await accessDeniedRecorder.RecordOutOfScopeAsync(table.Table, id, permissions, cancellationToken);
    }
}
