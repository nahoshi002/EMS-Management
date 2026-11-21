using System.Security.Cryptography;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Credentials;

/// <summary>
/// KT-01 (chốt 2026-11-22): quản trị "Cấp mật khẩu tạm". Hệ thống sinh mật khẩu đạt chính sách, chỉ trả về một lần; người dùng buộc
/// đổi ở lần đăng nhập kế tiếp; trạng thái khóa do nhập sai được xóa. Không có "quên mật khẩu" tự phục vụ (chưa có trong tài liệu nguồn).
/// </summary>
[RequirePermission(SecurityPermissions.User.ResetPassword)]
public sealed record IssueTemporaryPasswordCommand(Guid UserId) : ICommand<TemporaryPasswordDto>;

internal sealed class IssueTemporaryPasswordHandler(ISecurityDbContext db, IPasswordHasher hasher, TimeProvider clock)
    : ICommandHandler<IssueTemporaryPasswordCommand, TemporaryPasswordDto>
{
    public async Task<Result<TemporaryPasswordDto>> Handle(IssueTemporaryPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, cancellationToken);
        if (user is null) return CommonErrors.NotFound(nameof(User));

        var password = TemporaryPasswordGenerator.Generate();
        var hash = hasher.Hash(password);
        var now = clock.GetUtcNow();
        var credential = await db.UserCredentials.FirstOrDefaultAsync(c => c.UserId == user.Id, cancellationToken);
        if (credential is null) db.UserCredentials.Add(UserCredential.Issue(user.CompanyId, user.Id, hash, now));
        else credential.ResetTemporary(hash, now);

        db.RecordAccess("User", user.Id, "Temporary_Password_Issued"); // không ghi mật khẩu
        await db.SaveChangesAsync(cancellationToken);
        return new TemporaryPasswordDto(user.Id, user.LoginName, password);
    }
}

/// <summary>Mật khẩu tạm 12 ký tự ngẫu nhiên (CSPRNG): đủ chữ hoa, chữ thường, số, ký tự đặc biệt; bỏ ký tự dễ nhầm (0/O, 1/l/I).</summary>
public static class TemporaryPasswordGenerator
{
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Special = "!@#$%*?-";
    public const int Length = 12;

    public static string Generate()
    {
        var all = Upper + Lower + Digits + Special;
        var chars = new List<char> { Pick(Upper), Pick(Lower), Pick(Digits), Pick(Special) };
        while (chars.Count < Length) chars.Add(Pick(all));
        var result = chars.ToArray();
        RandomNumberGenerator.Shuffle(result.AsSpan());
        return new string(result);
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}
