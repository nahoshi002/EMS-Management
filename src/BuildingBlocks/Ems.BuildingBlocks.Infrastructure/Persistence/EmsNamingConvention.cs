using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Quy ước tên bảng/cột theo sổ dữ liệu 06 (docs/architecture/conventions.md, KT-03):
/// lớp <c>EquipmentCertificate</c> → bảng <c>Equipment_Certificate</c>;
/// thuộc tính <c>ValidUntilAt</c> → cột <c>Equipment_Certificate_Valid_Until_At</c>;
/// khóa chính <c>Id</c> → <c>{Bảng}_ID</c>; <c>CompanyId</c> → <c>Company_ID</c>;
/// khóa ngoại trong phân hệ <c>ParentDepartmentId</c> → <c>Parent_Department_ID</c> (không tiền tố).
/// Tham chiếu sang phân hệ khác (không mô hình hóa FK) phải khai báo <c>HasColumnName</c> tường minh.
/// Tên đã khai báo tường minh luôn được giữ nguyên.
/// </summary>
public static class EmsNamingConvention
{
    public static void Apply(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (entityType.IsOwned()) continue;

            var conventionType = (IConventionEntityType)entityType;
            if (!IsExplicit(conventionType.GetTableNameConfigurationSource()))
                entityType.SetTableName(ToPascalSnake(entityType.ClrType.Name));

            var table = entityType.GetTableName()!;
            foreach (var property in entityType.GetProperties())
            {
                if (IsExplicit(((IConventionProperty)property).GetColumnNameConfigurationSource())) continue;
                property.SetColumnName(ColumnName(table, property));
            }
        }
    }

    public static string ColumnName(string table, IReadOnlyProperty property)
    {
        var name = property.Name;
        if (name == "Id" && property.IsPrimaryKey()) return $"{table}_ID";
        if (name == "CompanyId") return "Company_ID";
        if (name == "RowVersion") return $"{table}_Row_Version";
        if (property.IsForeignKey() && name.EndsWith("Id", StringComparison.Ordinal)) return ToColumnPart(name);
        return $"{table}_{ToColumnPart(name)}";
    }

    /// <summary>"ParentDepartmentId" → "Parent_Department_Id"; "SLAPolicy" → "SLA_Policy".</summary>
    public static string ToPascalSnake(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i > 0 && char.IsUpper(c))
            {
                var prev = name[i - 1];
                var nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                if (char.IsLower(prev) || char.IsDigit(prev) || (char.IsUpper(prev) && nextIsLower)) sb.Append('_');
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Như <see cref="ToPascalSnake"/> nhưng hậu tố "_Id" viết thành "_ID" theo sổ 06.</summary>
    public static string ToColumnPart(string propertyName)
    {
        var snake = ToPascalSnake(propertyName);
        return snake.EndsWith("_Id", StringComparison.Ordinal) ? snake[..^3] + "_ID" : snake;
    }

    private static bool IsExplicit(ConfigurationSource? source) =>
        source is ConfigurationSource.Explicit or ConfigurationSource.DataAnnotation;
}
