using System.Security.Claims;
using Ems.BuildingBlocks.Application.Security;
using Microsoft.AspNetCore.Http;

namespace Ems.BuildingBlocks.Web.Security;

/// <summary>Tên claim trong token EMS.</summary>
public static class EmsClaimTypes
{
    public const string Subject = "sub";
    public const string CompanyId = "company_id";
    public const string LoginName = "login";
    public const string IssuedAt = "iat";
}

/// <summary>Người gọi hiện tại đọc từ claim của token đã xác thực.</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated =>
        Principal?.Identity?.IsAuthenticated == true && UserId != Guid.Empty && CompanyId != Guid.Empty;

    public Guid UserId => ReadGuid(EmsClaimTypes.Subject);

    public Guid CompanyId => ReadGuid(EmsClaimTypes.CompanyId);

    public string? LoginName => Principal?.FindFirstValue(EmsClaimTypes.LoginName);

    private Guid ReadGuid(string claimType) =>
        Guid.TryParse(Principal?.FindFirstValue(claimType), out var value) ? value : Guid.Empty;
}
