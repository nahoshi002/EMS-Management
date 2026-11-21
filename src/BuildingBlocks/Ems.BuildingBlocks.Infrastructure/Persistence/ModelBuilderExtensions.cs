using Ems.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>Hàm cấu hình EF dùng lại cho mọi phân hệ (tools/ModelGen/SPEC.md mục "Khóa và ràng buộc").</summary>
public static class ModelBuilderExtensions
{
    /// <summary>Unique index <c>(Company_ID, …)</c> cho trường "UK theo phạm vi". TODO NV-01: phạm vi và filtered index khi có lịch sử hiệu lực.</summary>
    public static IndexBuilder<T> HasCompanyUniqueIndex<T>(this EntityTypeBuilder<T> builder, params string[] propertyNames)
        where T : class, ICompanyScoped =>
        builder.HasIndex([nameof(ICompanyScoped.CompanyId), .. propertyNames]).IsUnique();

    /// <summary>
    /// FK ghép <c>(Company_ID, FK)</c> → <c>(Company_ID, PK)</c> để CSDL bảo đảm tham chiếu cùng công ty (BR-DATA-01).
    /// Không cascade (AGENTS.md quy tắc 10). Bắt buộc/tùy chọn suy ra từ kiểu nullable của trường FK.
    /// </summary>
    public static EntityTypeBuilder<TChild> HasCompanyScopedReference<TChild, TParent>(
        this EntityTypeBuilder<TChild> builder, string foreignKeyProperty)
        where TChild : class, ICompanyScoped
        where TParent : Entity, ICompanyScoped
    {
        builder.HasOne<TParent>()
            .WithMany()
            .HasForeignKey(nameof(ICompanyScoped.CompanyId), foreignKeyProperty)
            .HasPrincipalKey(nameof(ICompanyScoped.CompanyId), nameof(Entity.Id))
            .OnDelete(DeleteBehavior.NoAction);
        return builder;
    }

    /// <summary>Trạng thái lưu dạng chuỗi nvarchar(30) như sổ 06.</summary>
    public static PropertyBuilder<TEnum> HasStatusColumn<TEnum>(this PropertyBuilder<TEnum> builder, int maxLength = 30)
        where TEnum : struct, Enum =>
        builder.HasConversion<string>().HasMaxLength(maxLength).IsRequired();

    /// <summary>Annotation đánh dấu cột bí mật: Audit_Log chỉ ghi "đã đổi", không ghi giá trị (FR-SYS-007, KT-01 – mã băm mật khẩu).</summary>
    public const string AuditRedactedAnnotation = "Ems:AuditRedacted";

    /// <summary>Không ghi giá trị cột vào Audit_Log_Before_After (vd mã băm mật khẩu); vẫn ghi nhận cột đã đổi.</summary>
    public static PropertyBuilder<TProperty> IsAuditRedacted<TProperty>(this PropertyBuilder<TProperty> builder) =>
        builder.HasAnnotation(AuditRedactedAnnotation, true);
}
