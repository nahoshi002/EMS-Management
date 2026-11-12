using Ems.Tools.ModelGen.Config;

namespace Ems.Tools.ModelGen.Model;

/// <summary>Lớp cơ sở trong Ems.SharedKernel tương ứng với bộ trường dấu vết của thực thể.</summary>
public enum BaseKind
{
    /// <summary>Company: không có Company_ID, có Row_Version → AuditableEntity + ICompanyRoot.</summary>
    CompanyRoot,
    /// <summary>Có Company_ID, Created/Updated, Row_Version → CompanyEntity.</summary>
    CompanyScoped,
    /// <summary>Có Company_ID, chỉ Created, không Row_Version → AppendOnlyEntity (12 bảng chỉ thêm).</summary>
    AppendOnly,
    Unsupported,
}

public sealed record PropertyPlan(
    FieldDef Field, string Name, SqlType Type, string ClrType, bool IsBase, StatusConfig? Status, string? SensitivePermission,
    bool IsInternal = false)
{
    public bool Nullable => !Field.Required;
    public bool IsEnum => Status is not null;
    public string DeclaredType => ClrType + (Nullable ? "?" : string.Empty);
}

public sealed record EntityPlan(EntityDef Entity, string ClassName, BaseKind Kind, IReadOnlyList<PropertyPlan> Properties)
{
    public IEnumerable<PropertyPlan> Declared => Properties.Where(p => !p.IsBase);
    public bool HasRowVersion => Properties.Any(p => p.Name == "RowVersion");
    public bool HasUpdated => Properties.Any(p => p.Name == "UpdatedAt");
    public PropertyPlan? ByField(string fieldName) => Properties.FirstOrDefault(p => p.Field.Name == fieldName);
}

public static class Planner
{
    private static readonly HashSet<string> BaseProperties =
        ["Id", "CompanyId", "CreatedAt", "CreatedByUserId", "UpdatedAt", "UpdatedByUserId", "RowVersion"];

    public static EntityPlan Plan(EntityDef entity, ModelGenConfig config, ICollection<string> problems)
    {
        var className = Naming.ClassName(entity.Name);
        var names = entity.Fields.Select(f => Naming.PropertyName(entity, f)).ToList();
        var kind = DetectKind(names.ToHashSet());

        foreach (var duplicate in names.GroupBy(n => n).Where(g => g.Count() > 1))
            problems.Add($"{entity.Name}: nhiều trường cho ra cùng thuộc tính '{duplicate.Key}'.");
        if (names.Contains(className))
            problems.Add($"{entity.Name}: thuộc tính trùng tên lớp '{className}' (C# CS0542).");
        if (kind == BaseKind.Unsupported)
            problems.Add($"{entity.Name}: bộ trường dấu vết không khớp lớp cơ sở nào (Company_ID/Created/Updated/Row_Version).");

        var properties = new List<PropertyPlan>();
        for (var i = 0; i < entity.Fields.Count; i++)
        {
            var field = entity.Fields[i];
            var name = names[i];
            var type = SqlType.Parse(field.SqlType);
            var clr = type.ClrType;
            if (clr is null) problems.Add($"{entity.Name}.{field.Name}: kiểu SQL chưa hỗ trợ '{field.SqlType}'.");

            var key = $"{entity.Name}.{field.Name}";
            config.StatusValues.TryGetValue(key, out var status);
            config.SensitiveFields.TryGetValue(key, out var sensitive);
            if (status is not null) clr = className + name;

            properties.Add(new PropertyPlan(field, name, type, clr ?? "object",
                kind != BaseKind.Unsupported && BaseProperties.Contains(name), status, sensitive, config.InternalFields.Contains(key)));
        }

        return new EntityPlan(entity, className, kind, properties);
    }

    private static BaseKind DetectKind(HashSet<string> names)
    {
        var company = names.Contains("CompanyId");
        var rowVersion = names.Contains("RowVersion");
        var created = names.Contains("CreatedAt") && names.Contains("CreatedByUserId");
        var updated = names.Contains("UpdatedAt") && names.Contains("UpdatedByUserId");

        return (company, rowVersion, created, updated) switch
        {
            (false, true, true, true) => BaseKind.CompanyRoot,
            (true, true, true, true) => BaseKind.CompanyScoped,
            (true, false, true, false) => BaseKind.AppendOnly,
            _ => BaseKind.Unsupported,
        };
    }
}
