using System.Reflection;
using Ems.BuildingBlocks.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

namespace Ems.BuildingBlocks.Web.Security;

/// <summary>Kiểm quyền của lệnh ngay ở tầng phân quyền (trước khi đọc body / tệp đính kèm) – mã quyền lấy từ <see cref="RequirePermissionAttribute"/>.</summary>
public sealed class EarlyPermissionRequirement(string request, IReadOnlyList<string> codes) : IAuthorizationRequirement
{
    public string Request { get; } = request;

    public IReadOnlyList<string> Codes { get; } = codes;
}

internal sealed class EarlyPermissionHandler(IPermissionService permissions, IAccessDeniedRecorder denied) : AuthorizationHandler<EarlyPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, EarlyPermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true) return;
        foreach (var code in requirement.Codes)
        {
            if (await permissions.HasPermissionAsync(code)) continue;
            await denied.RecordAsync(requirement.Request, code); // cùng nhật ký với pipeline use case
            context.Fail();
            return;
        }
        context.Succeed(requirement);
    }
}

public static class EarlyPermissionExtensions
{
    /// <summary>
    /// Rà soát bảo mật 2026-11-15 (mức Thấp): endpoint đọc tham số/tệp trước khi gửi lệnh (chuyển mã trạng thái, multipart…) trả 400/415 cho người không
    /// có quyền thay vì 403. Gắn vào các endpoint đó để người không có quyền của lệnh nhận 403 trước mọi kiểm tra định dạng. Phạm vi dữ liệu (đơn vị,
    /// của tôi) vẫn do pipeline use case kiểm như cũ.
    /// </summary>
    public static RouteHandlerBuilder RequirePermissionOf<TRequest>(this RouteHandlerBuilder builder)
    {
        var codes = typeof(TRequest).GetCustomAttributes<RequirePermissionAttribute>().Select(a => a.PermissionCode).ToList();
        if (codes.Count == 0)
            throw new InvalidOperationException($"{typeof(TRequest).Name} không khai báo [RequirePermission] – không dùng được RequirePermissionOf.");
        return builder.RequireAuthorization(new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
            .AddRequirements(new EarlyPermissionRequirement(typeof(TRequest).Name, codes)).Build());
    }
}
