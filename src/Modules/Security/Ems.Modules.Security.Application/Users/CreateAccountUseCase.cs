using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Application.Credentials;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Users;

/// <summary>Cách đặt mật khẩu khi tạo tài khoản: hệ thống sinh mật khẩu tạm, hoặc người tạo tự nhập.</summary>
public static class AccountPasswordModes
{
    public const string Generate = "Generate";
    public const string Manual = "Manual";
}

/// <summary>
/// Tạo tài khoản cho nhân viên kèm mật khẩu ban đầu trong MỘT bước (chủ dự án chốt 2026-12-10): tài khoản gắn hồ sơ nhân viên; mật khẩu do hệ thống
/// sinh (trả về một lần) hoặc người tạo tự nhập (phải đạt chính sách KT-01: ≥ 8 ký tự, có chữ hoa và ký tự đặc biệt); người dùng BUỘC đổi ở lần đăng
/// nhập đầu. Đặt mật khẩu là quyền "cấp mật khẩu tạm" nên cần thêm IAM.User.ResetPassword. Không ghi mật khẩu vào nhật ký.
/// </summary>
[RequirePermission(SecurityPermissions.User.Create)]
public sealed record CreateUserAccountCommand(string LoginName, Guid EmployeeId, string PasswordMode, string? Password) : ICommand<CreatedAccountDto>;

internal sealed class CreateUserAccountValidator : AbstractValidator<CreateUserAccountCommand>
{
    public CreateUserAccountValidator()
    {
        RuleFor(x => x.LoginName).RequiredText(100);
        RuleFor(x => x.EmployeeId).RequiredId();
        RuleFor(x => x.PasswordMode).Must(m => m is AccountPasswordModes.Generate or AccountPasswordModes.Manual)
            .WithMessage(_ => Texts.T("Chọn cách đặt mật khẩu: hệ thống sinh hoặc tự nhập."));
        RuleFor(x => x.Password).NotEmpty().When(x => x.PasswordMode == AccountPasswordModes.Manual)
            .WithMessage(_ => Texts.T("Nhập mật khẩu ban đầu."));
        RuleFor(x => x.Password).MaximumLength(128).WithMessage(_ => Texts.T("Mật khẩu tối đa 128 ký tự."));
    }
}

internal sealed class CreateUserAccountHandler(
    ISecurityDbContext db,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IPasswordHasher hasher,
    TimeProvider clock,
    Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi humanResource) : ICommandHandler<CreateUserAccountCommand, CreatedAccountDto>
{
    public async Task<Result<CreatedAccountDto>> Handle(CreateUserAccountCommand command, CancellationToken cancellationToken)
    {
        if (!await permissions.HasPermissionAsync(SecurityPermissions.User.ResetPassword, cancellationToken))
            return Error.Forbidden("IAM_PASSWORD_PERMISSION_REQUIRED", Texts.T("Đặt mật khẩu ban đầu cần thêm quyền \"Cấp mật khẩu tạm\"."));

        var login = command.LoginName.Trim();
        if (await db.Users.AnyAsync(u => u.LoginName == login, cancellationToken)) return SecurityErrors.DuplicateLoginName;
        if (!await humanResource.EmployeeExistsAsync(command.EmployeeId, cancellationToken)) return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        if (await db.Users.AnyAsync(u => u.EmployeeId == command.EmployeeId && u.Status == UserStatus.Active, cancellationToken))
            return SecurityErrors.EmployeeHasActiveUser;

        string password;
        if (command.PasswordMode == AccountPasswordModes.Manual)
        {
            password = command.Password!;
            if (UserCredential.CheckStrength(password) is { } weak) return weak;
            if (password.Contains(login, StringComparison.OrdinalIgnoreCase))
                return Error.Validation("password", Texts.T("Mật khẩu không được chứa tên đăng nhập."));
        }
        else password = TemporaryPasswordGenerator.Generate();

        var user = User.Create(currentUser.CompanyId, login, UserType.Employee, command.EmployeeId, null);
        db.Users.Add(user);
        // Mật khẩu ban đầu luôn là mật khẩu tạm: MustChange = true → đăng nhập lần đầu phải đổi (KT-01).
        db.UserCredentials.Add(UserCredential.Issue(user.CompanyId, user.Id, hasher.Hash(password), clock.GetUtcNow()));
        db.RecordAccess("User", user.Id, "Account_Created_With_Password", new { mode = command.PasswordMode }); // không ghi mật khẩu
        await db.SaveChangesAsync(cancellationToken);
        // Chỉ trả lại mật khẩu khi hệ thống sinh (người tạo tự nhập thì đã biết) – một lần, không lưu ở đâu khác.
        return new CreatedAccountDto(user.ToDto(), command.PasswordMode == AccountPasswordModes.Generate ? password : null);
    }
}

/// <summary>
/// Tra cứu nhân viên gọn cho người tạo tài khoản (chủ dự án chốt 2026-12-10): người có IAM.User.Create tìm theo mã/họ tên mà KHÔNG cần
/// HR.Employee.Read – chỉ trả mã, họ tên và việc đã có tài khoản đang hoạt động hay chưa (không lương, liên hệ, hồ sơ hạn chế – AC12).
/// Gõ ít nhất 2 ký tự, tối đa 20 kết quả; nhân viên đã nghỉ (Inactive) không hiện.
/// </summary>
[RequirePermission(SecurityPermissions.User.Create)]
public sealed record LookupAccountEmployeesQuery(string? Search) : IQuery<IReadOnlyList<AccountEmployeeOptionDto>>;

internal sealed class LookupAccountEmployeesHandler(ISecurityDbContext db, Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi humanResource)
    : IQueryHandler<LookupAccountEmployeesQuery, IReadOnlyList<AccountEmployeeOptionDto>>
{
    public const int MinSearchLength = 2;
    public const int MaxResults = 20;

    public async Task<Result<IReadOnlyList<AccountEmployeeOptionDto>>> Handle(LookupAccountEmployeesQuery query, CancellationToken cancellationToken)
    {
        var search = (query.Search ?? "").Trim();
        if (search.Length < MinSearchLength) return Result.Success<IReadOnlyList<AccountEmployeeOptionDto>>([]);
        if (search.Length > 100) return Error.Validation("search", Texts.T("Từ khóa tìm tối đa 100 ký tự."));
        var found = await humanResource.SearchEmployeeNamesAsync(search, MaxResults, cancellationToken);
        var ids = found.Select(e => e.EmployeeId).ToList();
        var withAccount = await db.Users.AsNoTracking().Where(u => u.EmployeeId != null && ids.Contains(u.EmployeeId.Value) && u.Status == UserStatus.Active)
            .Select(u => u.EmployeeId!.Value).Distinct().ToListAsync(cancellationToken);
        return found.Select(e => new AccountEmployeeOptionDto(e.EmployeeId, e.Code, e.Name, withAccount.Contains(e.EmployeeId))).ToList();
    }
}
