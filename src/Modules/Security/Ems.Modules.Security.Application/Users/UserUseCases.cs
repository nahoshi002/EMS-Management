using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Security.Application.Abstractions;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Security.Application.Users;

// API-IAM-01..04 · FR-IAM-001 (tài khoản), FR-IAM-007 (khóa và thu hồi phiên), SQ02, AC01.

[RequirePermission(SecurityPermissions.User.Read)]
public sealed record ListUsersQuery(PageRequest Page, string? Search, UserStatus? Status, UserType? Type) : IQuery<PagedResult<UserDto>>;

internal sealed class ListUsersHandler(ISecurityDbContext db) : IQueryHandler<ListUsersQuery, PagedResult<UserDto>>
{
    private static readonly SortMap<User> Sort = new SortMap<User>()
        .Add("loginName", u => u.LoginName).Add("status", u => u.Status).Add("type", u => u.Type).Add("createdAt", u => u.CreatedAt)
        .Default("loginName");

    public Task<Result<PagedResult<UserDto>>> Handle(ListUsersQuery query, CancellationToken cancellationToken)
    {
        var search = query.Search?.Trim();
        return db.Users.AsNoTracking()
            .WhereIf(!string.IsNullOrEmpty(search), u => u.LoginName.Contains(search!))
            .WhereIf(query.Status.HasValue, u => u.Status == query.Status)
            .WhereIf(query.Type.HasValue, u => u.Type == query.Type)
            .ToPageAsync(query.Page, Sort, Mappings.UserProjection, cancellationToken);
    }
}

[RequirePermission(SecurityPermissions.User.Read)]
public sealed record GetUserQuery(Guid Id) : IQuery<UserDto>;

internal sealed class GetUserHandler(ISecurityDbContext db) : IQueryHandler<GetUserQuery, UserDto>
{
    public async Task<Result<UserDto>> Handle(GetUserQuery query, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == query.Id).Select(Mappings.UserProjection).FirstOrDefaultAsync(cancellationToken);
        return user is null ? CommonErrors.NotFound(nameof(User)) : user;
    }
}

[RequirePermission(SecurityPermissions.User.Create)]
public sealed record CreateUserCommand(string LoginName, string Type, Guid? EmployeeId, string? IdentitySubject) : ICommand<UserDto>;

[RequirePermission(SecurityPermissions.User.Update)]
public sealed record UpdateUserCommand(Guid Id, byte[] RowVersion, string LoginName, string Type, Guid? EmployeeId, string? IdentitySubject)
    : ICommand<UserDto>;

[RequirePermission(SecurityPermissions.User.Lock)]
public sealed record LockUserCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<UserDto>;

[RequirePermission(SecurityPermissions.User.Lock)]
public sealed record UnlockUserCommand(Guid Id, byte[] RowVersion) : ICommand<UserDto>;

internal sealed class CreateUserValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.LoginName).RequiredText(200);
        RuleFor(x => x.Type).IsEnumName(typeof(UserType), caseSensitive: false);
        RuleFor(x => x.EmployeeId).OptionalId();
        RuleFor(x => x.IdentitySubject).OptionalText(300);
    }
}

internal sealed class UpdateUserValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserValidator()
    {
        RuleFor(x => x.LoginName).RequiredText(200);
        RuleFor(x => x.Type).IsEnumName(typeof(UserType), caseSensitive: false);
        RuleFor(x => x.EmployeeId).OptionalId();
        RuleFor(x => x.IdentitySubject).OptionalText(300);
    }
}

internal sealed class LockUserValidator : AbstractValidator<LockUserCommand>
{
    public LockUserValidator() => RuleFor(x => x.Reason).Reason();
}

internal sealed class UserCommandHandlers(
    ISecurityDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi humanResource) :
    ICommandHandler<CreateUserCommand, UserDto>,
    ICommandHandler<UpdateUserCommand, UserDto>,
    ICommandHandler<LockUserCommand, UserDto>,
    ICommandHandler<UnlockUserCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(CreateUserCommand command, CancellationToken cancellationToken)
    {
        var login = command.LoginName.Trim();
        var check = await CheckUniquenessAsync(null, login, command.EmployeeId, cancellationToken);
        if (check.IsFailure) return check.Error;
        var employee = await CheckEmployeeAsync(command.EmployeeId, cancellationToken);
        if (employee.IsFailure) return employee.Error;

        var user = User.Create(currentUser.CompanyId, login, Enum.Parse<UserType>(command.Type, ignoreCase: true),
            command.EmployeeId, command.IdentitySubject);
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        return user.ToDto();
    }

    public async Task<Result<UserDto>> Handle(UpdateUserCommand command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.Id, cancellationToken);
        if (user is null) return CommonErrors.NotFound(nameof(User));

        var version = db.CheckAndTrackVersion(user, command.RowVersion);
        if (version.IsFailure) return version.Error;

        var login = command.LoginName.Trim();
        var check = await CheckUniquenessAsync(user.Id, login, user.Status == UserStatus.Active ? command.EmployeeId : null, cancellationToken);
        if (check.IsFailure) return check.Error;
        if (command.EmployeeId != user.EmployeeId)
        {
            var employee = await CheckEmployeeAsync(command.EmployeeId, cancellationToken);
            if (employee.IsFailure) return employee.Error;
        }

        user.Update(login, Enum.Parse<UserType>(command.Type, ignoreCase: true), command.EmployeeId, command.IdentitySubject);
        await db.SaveChangesAsync(cancellationToken);
        return user.ToDto();
    }

    /// <summary>FR-IAM-007: khóa tài khoản + Session_Revocation + Outbox (UserLockedEvent) trong cùng transaction.</summary>
    public async Task<Result<UserDto>> Handle(LockUserCommand command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.Id, cancellationToken);
        if (user is null) return CommonErrors.NotFound(nameof(User));

        var version = db.CheckAndTrackVersion(user, command.RowVersion);
        if (version.IsFailure) return version.Error;

        db.SessionRevocations.Add(user.Lock(command.Reason, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        return user.ToDto();
    }

    public async Task<Result<UserDto>> Handle(UnlockUserCommand command, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.Id, cancellationToken);
        if (user is null) return CommonErrors.NotFound(nameof(User));

        var version = db.CheckAndTrackVersion(user, command.RowVersion);
        if (version.IsFailure) return version.Error;

        // FR-IAM-001: mở lại không được tạo tài khoản hoạt động thứ hai cho cùng nhân viên.
        var check = await CheckUniquenessAsync(user.Id, user.LoginName, user.EmployeeId, cancellationToken);
        if (check.IsFailure) return check.Error;

        user.Unlock();
        // KT-01: mở khóa = về lại từ đầu thang khóa mật khẩu (kể cả khóa vĩnh viễn do sai sau cảnh báo).
        var credential = await db.UserCredentials.FirstOrDefaultAsync(c => c.UserId == user.Id, cancellationToken);
        credential?.ClearLock();
        await db.SaveChangesAsync(cancellationToken);
        return user.ToDto();
    }

    /// <summary>Hồ sơ nhân viên thuộc HR: kiểm tra qua hợp đồng công khai (BR-DATA-01, không FK xuyên phân hệ).</summary>
    private async Task<Result> CheckEmployeeAsync(Guid? employeeId, CancellationToken cancellationToken) =>
        employeeId is { } id && !await humanResource.EmployeeExistsAsync(id, cancellationToken)
            ? CommonErrors.ReferenceNotFound("Employee", "employeeId")
            : Result.Success();

    private async Task<Result> CheckUniquenessAsync(Guid? userId, string loginName, Guid? employeeId, CancellationToken cancellationToken)
    {
        // Tên đăng nhập phải duy nhất trong công ty để xác định được người đăng nhập (sổ 06 chưa đánh dấu UK – NV-01).
        if (await db.Users.AnyAsync(u => u.LoginName == loginName && u.Id != userId, cancellationToken))
            return SecurityErrors.DuplicateLoginName;

        if (employeeId is { } employee &&
            await db.Users.AnyAsync(u => u.EmployeeId == employee && u.Status == UserStatus.Active && u.Id != userId, cancellationToken))
            return SecurityErrors.EmployeeHasActiveUser;

        return Result.Success();
    }
}

/// <summary>Thông tin người dùng hiện tại và danh sách quyền (để giao diện ẩn/hiện; API vẫn kiểm tra lại).</summary>
[AllowAuthenticated]
public sealed record GetCurrentUserQuery : IQuery<CurrentUserDto>;

internal sealed class GetCurrentUserHandler(ISecurityDbContext db, ICurrentUser currentUser, IPermissionService permissions)
    : IQueryHandler<GetCurrentUserQuery, CurrentUserDto>
{
    public async Task<Result<CurrentUserDto>> Handle(GetCurrentUserQuery query, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == currentUser.UserId, cancellationToken);
        if (user is null) return CommonErrors.NotFound(nameof(User));

        var codes = await permissions.GetGrantedCodesAsync(cancellationToken);
        var preference = await db.UserPreferences.AsNoTracking().Where(p => p.UserId == user.Id)
            .Select(p => new { p.Language, p.Theme }).FirstOrDefaultAsync(cancellationToken);
        return new CurrentUserDto(user.Id, user.CompanyId, user.LoginName, user.Type.ToString(), codes, user.EmployeeId,
            preference?.Language ?? Languages.Default, preference?.Theme ?? UserPreference.DefaultTheme);
    }
}

/// <summary>Người dùng tự đổi ngôn ngữ giao diện (2026-11-29): chỉ tài khoản đang đăng nhập, không cần quyền riêng. Trả ngôn ngữ đã lưu.</summary>
[AllowAuthenticated]
public sealed record SetMyLanguageCommand(string? Language) : ICommand<string>;

internal sealed class SetMyLanguageHandler(ISecurityDbContext db, ICurrentUser currentUser) : ICommandHandler<SetMyLanguageCommand, string>
{
    public async Task<Result<string>> Handle(SetMyLanguageCommand command, CancellationToken cancellationToken)
    {
        if (Languages.Match(command.Language) is not { } language) return UserPreference.LanguageNotSupported;
        var preference = await db.UserPreferences.FirstOrDefaultAsync(p => p.UserId == currentUser.UserId, cancellationToken);
        if (preference is null) db.UserPreferences.Add(UserPreference.Create(currentUser.CompanyId, currentUser.UserId, language));
        else preference.SetLanguage(language);
        await db.SaveChangesAsync(cancellationToken);
        return language;
    }
}

/// <summary>Người dùng tự đổi chế độ giao diện Sáng/Tối/Theo máy (2026-12-06): chỉ tài khoản đang đăng nhập, không cần quyền riêng.</summary>
[AllowAuthenticated]
public sealed record SetMyThemeCommand(string? Theme) : ICommand<string>;

internal sealed class SetMyThemeHandler(ISecurityDbContext db, ICurrentUser currentUser) : ICommandHandler<SetMyThemeCommand, string>
{
    public async Task<Result<string>> Handle(SetMyThemeCommand command, CancellationToken cancellationToken)
    {
        if (UserPreference.MatchTheme(command.Theme) is not { } theme) return UserPreference.ThemeNotSupported;
        var preference = await db.UserPreferences.FirstOrDefaultAsync(p => p.UserId == currentUser.UserId, cancellationToken);
        if (preference is null)
        {
            preference = UserPreference.Create(currentUser.CompanyId, currentUser.UserId, LanguageContext.Current);
            db.UserPreferences.Add(preference);
        }
        preference.SetTheme(theme);
        await db.SaveChangesAsync(cancellationToken);
        return theme;
    }
}
