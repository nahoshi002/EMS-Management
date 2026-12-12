using System.Reflection;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Kiểm tra quyền ở đầu mọi use case (AC12, FR-IAM-003, BR-IAM-01, NFR-SEC-001):
/// chưa đăng nhập → 401; yêu cầu không khai báo quyền hoặc thiếu quyền → 403 và ghi nhật ký.
/// Phạm vi công ty được bảo đảm thêm bởi bộ lọc toàn cục trong DbContext.
/// </summary>
public sealed class AuthorizationBehavior<TRequest, TResponse>(
    ICurrentUser currentUser,
    IPermissionService permissionService,
    IAccessDeniedRecorder accessDeniedRecorder,
    IScopeDenials scopeDenials)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : Result
{
    private static readonly string[] RequiredPermissions = typeof(TRequest)
        .GetCustomAttributes<RequirePermissionAttribute>(inherit: true)
        .Select(a => a.PermissionCode)
        .ToArray();

    private static readonly bool AllowAnyAuthenticated = typeof(TRequest).IsDefined(typeof(AllowAuthenticatedAttribute), inherit: true);

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) return ResultFactory.Failure<TResponse>(CommonErrors.Unauthenticated);

        if (RequiredPermissions.Length == 0)
        {
            if (AllowAnyAuthenticated) return await next();

            // Mặc định từ chối khi yêu cầu chưa khai báo quyền (BR-IAM-01).
            await accessDeniedRecorder.RecordAsync(typeof(TRequest).Name, "<chưa khai báo>", cancellationToken);
            return ResultFactory.Failure<TResponse>(CommonErrors.Forbidden);
        }

        foreach (var permission in RequiredPermissions)
        {
            if (await permissionService.HasPermissionAsync(permission, cancellationToken)) continue;

            await accessDeniedRecorder.RecordAsync(typeof(TRequest).Name, permission, cancellationToken);
            return ResultFactory.Failure<TResponse>(CommonErrors.Forbidden);
        }

        var response = await next();
        // LN-C17 (AC12): hồ sơ có thật nhưng ngoài phạm vi → vẫn 404, ghi "Access_Denied" một lần cho yêu cầu.
        if (response.IsFailure && response.Error.Type == ErrorType.NotFound && scopeDenials.TakeUnrecorded() is { } denied)
            await accessDeniedRecorder.RecordOutOfScopeAsync(denied.ResourceType, denied.ResourceId, string.Join(",", RequiredPermissions), cancellationToken);
        return response;
    }
}
