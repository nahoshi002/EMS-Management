using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Permissions;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Security.Infrastructure.Persistence;

// Company_ID tham chiếu [Organization].[Company] ở phân hệ khác: không FK trong context này (sẵn sàng tách dịch vụ).

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        // Bảng trùng từ khóa T-SQL: EF luôn sinh [Security].[User] (AGENTS.md quy tắc 13).
        builder.HasKey(x => x.Id);
        builder.Property(x => x.LoginName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.IdentitySubject).HasMaxLength(300);
        builder.Property(x => x.Type).HasStatusColumn();
        builder.Property(x => x.Status).HasStatusColumn();
        builder.Property(x => x.EmployeeId).HasColumnName("Employee_ID"); // → [Human_Resource].[Employee]

        builder.HasIndex(x => new { x.CompanyId, x.LoginName });
        // FR-IAM-001: tối đa một tài khoản đang hoạt động cho mỗi nhân viên.
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId })
            .IsUnique()
            .HasFilter("[Employee_ID] IS NOT NULL AND [User_Status] = N'Active'");
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasStatusColumn();
        builder.HasCompanyUniqueIndex(nameof(Role.Code));
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Resource).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(50).IsRequired();
        builder.Property(x => x.SensitiveField).HasMaxLength(100);
        builder.HasCompanyUniqueIndex(nameof(Permission.Code));
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Ignore(x => x.Period);
        builder.Property(x => x.ScopeType).HasStatusColumn();
        builder.HasCompanyScopedReference<UserRole, User>(nameof(UserRole.UserId));
        builder.HasCompanyScopedReference<UserRole, Role>(nameof(UserRole.RoleId));
        builder.HasIndex(x => new { x.UserId, x.EffectiveFrom });
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ScopePolicy).HasMaxLength(100).IsRequired();
        builder.HasCompanyScopedReference<RolePermission, Role>(nameof(RolePermission.RoleId));
        builder.HasCompanyScopedReference<RolePermission, Permission>(nameof(RolePermission.PermissionId));
        builder.HasIndex(x => new { x.CompanyId, x.RoleId, x.PermissionId }).IsUnique();
    }
}

internal sealed class DelegationConfiguration : IEntityTypeConfiguration<Delegation>
{
    public void Configure(EntityTypeBuilder<Delegation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.FromUserId).HasColumnName("From_User_ID");
        builder.Property(x => x.ToUserId).HasColumnName("To_User_ID");
        builder.Property(x => x.ScopeType).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Status).HasStatusColumn();
        builder.HasCompanyScopedReference<Delegation, User>(nameof(Delegation.FromUserId));
        builder.HasCompanyScopedReference<Delegation, User>(nameof(Delegation.ToUserId));
        // Tra ủy quyền đang hiệu lực của người được ủy quyền lúc ra quyết định.
        builder.HasIndex(x => new { x.ToUserId, x.FromUserId, x.EffectiveFrom });
    }
}

internal sealed class SessionRevocationConfiguration : IEntityTypeConfiguration<SessionRevocation>
{
    public void Configure(EntityTypeBuilder<SessionRevocation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.HasCompanyScopedReference<SessionRevocation, User>(nameof(SessionRevocation.UserId));
        builder.HasIndex(x => new { x.UserId, x.RevokedAt });
    }
}

/// <summary>KT-01 (chốt 2026-11-22): mật khẩu tài khoản EMS, 1–1 với User (cùng schema Security nên có FK).</summary>
internal sealed partial class UserCredentialConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<UserCredential> builder)
    {
        builder.HasCompanyScopedReference<UserCredential, User>(nameof(UserCredential.UserId));
        builder.HasCompanyUniqueIndex(nameof(UserCredential.UserId));
        builder.Property(x => x.PasswordHash).IsAuditRedacted(); // Audit_Log không chứa mã băm mật khẩu
    }
}

/// <summary>2026-11-29: tùy chọn cá nhân (ngôn ngữ giao diện), 1–1 với User.</summary>
internal sealed partial class UserPreferenceConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<UserPreference> builder)
    {
        builder.HasCompanyScopedReference<UserPreference, User>(nameof(UserPreference.UserId));
        builder.HasCompanyUniqueIndex(nameof(UserPreference.UserId));
    }
}
