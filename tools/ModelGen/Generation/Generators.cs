using Ems.Tools.ModelGen.Config;
using Ems.Tools.ModelGen.Model;

namespace Ems.Tools.ModelGen.Generation;

/// <summary>Bốn loại tệp theo SPEC.md "Đầu ra" (+ mapping chiếu entity → DTO cho tầng Application).</summary>
internal static class Generators
{
    public static string Entity(EntityPlan plan, TargetConfig target)
    {
        var w = new CodeWriter().Header();
        w.Line("using Ems.SharedKernel.Domain;").Line();
        w.Line($"namespace {target.Namespace}.Domain;").Line();
        w.Doc($"[{plan.Entity.Schema}].[{plan.Entity.Name}] – {plan.Entity.Purpose} (phân hệ {plan.Entity.Module}). " +
              (plan.Entity.IsExtension ? $"BẢNG MỞ RỘNG ngoài sổ 06 – {plan.Entity.Extension}. " : string.Empty) +
              "Hành vi viết trong partial class cùng tên ngoài thư mục Generated/.");

        var baseType = plan.Kind switch
        {
            BaseKind.CompanyRoot => "AuditableEntity, ICompanyRoot",
            BaseKind.AppendOnly => "AppendOnlyEntity",
            _ => "CompanyEntity",
        };
        w.Line($"public sealed partial class {plan.ClassName} : {baseType}").Open();
        w.Line($"private {plan.ClassName}() {{ }}");

        foreach (var property in plan.Declared)
        {
            w.Line().Doc(Describe(property));
            var initializer = !property.Nullable && property.ClrType == "string" ? " = null!;" : string.Empty;
            w.Line($"public {property.DeclaredType} {property.Name} {{ get; private set; }}{initializer}");
        }
        w.Close();

        foreach (var property in plan.Declared.Where(p => p.IsEnum))
        {
            w.Line().Doc($"{property.Field.Name}. {property.Status!.Note ?? "Giá trị theo sổ 06."}");
            w.Line($"public enum {property.ClrType}").Open();
            foreach (var value in property.Status.Values) w.Line($"{value},");
            w.Close();
        }

        return w.ToString();
    }

    public static string Configuration(EntityPlan plan, TargetConfig target, DataModel model)
    {
        var c = plan.ClassName;
        var w = new CodeWriter().Header();
        w.Line("using Ems.BuildingBlocks.Infrastructure.Persistence;");
        w.Line($"using {target.Namespace}.Domain;");
        w.Line("using Microsoft.EntityFrameworkCore;");
        w.Line("using Microsoft.EntityFrameworkCore.Metadata.Builders;").Line();
        w.Line($"namespace {target.Namespace}.Infrastructure.Persistence;").Line();
        w.Line($"internal sealed partial class {c}Configuration : IEntityTypeConfiguration<{c}>").Open();
        w.Line($"public void Configure(EntityTypeBuilder<{c}> builder)").Open();
        w.Line($"builder.ToTable(\"{plan.Entity.Name}\", \"{plan.Entity.Schema}\");");
        w.Line("builder.HasKey(x => x.Id);");
        foreach (var property in plan.Properties)
            w.Line($"builder.Property(x => x.{property.Name}).HasColumnName(\"{property.Field.Name}\"){Facets(property)};");

        // Khóa ngoại.
        var foreignKeys = model.ForeignKeys.Where(f => f.Child == plan.Entity.Name).ToList();

        // Khóa duy nhất theo phạm vi.
        var unique = plan.Declared.Where(p => p.Field.IsScopedUnique).ToList();
        if (unique.Count > 0)
        {
            w.Line().Line("// UK theo phạm vi (sổ 06) – duy nhất trong công ty. TODO NV-01: phạm vi và filtered index theo hiệu lực.");
            var version = plan.Declared.FirstOrDefault(p => p.Name.EndsWith("VersionNumber", StringComparison.Ordinal));
            // "Số phiên bản duy nhất theo hồ sơ cha": khi số phiên bản là UK duy nhất của bảng (vd Document_Version),
            // hồ sơ cha là FK bắt buộc đầu tiên (vd Document_ID) → unique (Company_ID, Document_ID, Version_Number).
            var parentKey = version is not null && unique.Count == 1
                ? plan.Declared.FirstOrDefault(p => p.Field.Required && p.Field.Name != "Company_ID"
                                                    && foreignKeys.Any(f => f.Field == p.Field.Name && f.Scope != ForeignKeyDef.AuditScope))
                : null;
            if (parentKey is not null)
                w.Line($"// Số phiên bản duy nhất theo hồ sơ cha ({parentKey.Field.Name}).");
            // Không có FK bắt buộc nhưng có các FK tùy chọn thay thế nhau (vd Equipment_Requirement: theo nhóm HOẶC theo thiết bị):
            // "duy nhất theo hồ sơ cha và phạm vi" = (các FK cha, trường Kind nếu có, số phiên bản). SQL Server coi NULL bằng nhau
            // trong unique index nên mỗi tổ hợp cha + loại có dãy số phiên bản riêng.
            var optionalParents = version is not null && unique.Count == 1 && parentKey is null
                ? plan.Declared.Where(p => !p.Field.Required
                                           && foreignKeys.Any(f => f.Field == p.Field.Name && f.Scope != ForeignKeyDef.AuditScope
                                                                   && target.Entities.Contains(f.Parent)))
                    .Select(p => p.Name).ToList()
                : [];
            if (optionalParents.Count > 0)
            {
                var kind = plan.Declared.FirstOrDefault(p => p.Name == "Kind");
                if (kind is not null) optionalParents.Add(kind.Name);
                w.Line($"// Số phiên bản duy nhất theo hồ sơ cha và phạm vi ({string.Join(", ", optionalParents)}).");
            }
            var scoped = version is not null && target.VersionScope.TryGetValue(plan.Entity.Name, out var scopeFields)
                ? plan.Declared.Where(p => scopeFields.Contains(p.Field.Name)).Select(p => p.Name).ToList()
                : null;
            if (scoped is { Count: > 0 })
                w.Line($"// Số phiên bản duy nhất theo mã hồ sơ ({string.Join(", ", scoped)}) – modelgen.json versionScope.");
            var groups = version is null
                ? unique.Select(u => new[] { u.Name }).ToList()
                : scoped is { Count: > 0 }
                    ? [[.. scoped, version.Name]]
                : parentKey is not null
                    ? [[parentKey.Name, version.Name]]
                    : optionalParents.Count > 0
                        ? [[.. optionalParents, version.Name]]
                        : [unique.Select(u => u.Name).Append(version.Name).Distinct().ToArray()];
            foreach (var group in groups)
            {
                var names = string.Join(", ", group.Select(n => $"nameof({c}.{n})"));
                w.Line(plan.Kind == BaseKind.CompanyRoot
                    ? $"builder.HasIndex({names}).IsUnique();"
                    : $"builder.HasCompanyUniqueIndex({names});");
            }
        }

        var inTarget = foreignKeys.Where(f => f.Scope != ForeignKeyDef.AuditScope && target.Entities.Contains(f.Parent)).ToList();
        var crossModule = foreignKeys.Where(f => f.Scope != ForeignKeyDef.AuditScope && !target.Entities.Contains(f.Parent)).ToList();

        if (inTarget.Count > 0)
        {
            w.Line().Line("// FK trong phân hệ: FK ghép (Company_ID, FK) → (Company_ID, PK), không cascade (BR-DATA-01, quy tắc 10).");
            foreach (var fk in inTarget)
            {
                var property = plan.ByField(fk.Field)!;
                var parent = Naming.ClassName(fk.Parent);
                var parentPlan = Planner.Plan(model.Find(fk.Parent)!, new ModelGenConfig(), []);
                // Bảng cha có Company_ID (kể cả bảng chỉ thêm) → FK ghép; chỉ Company (gốc) dùng FK đơn.
                w.Line(fk.Field == "Company_ID" || parentPlan.Kind is not (BaseKind.CompanyScoped or BaseKind.AppendOnly)
                    ? $"builder.HasOne<{parent}>().WithMany().HasForeignKey(x => x.{property.Name}).OnDelete(DeleteBehavior.NoAction);"
                    : $"builder.HasCompanyScopedReference<{c}, {parent}>(nameof({c}.{property.Name}));");
            }
        }

        if (crossModule.Count > 0)
        {
            w.Line().Line("// FK sang phân hệ khác: không tạo ràng buộc trong context này (sẵn sàng tách dịch vụ);");
            w.Line("// kiểm tra tồn tại qua Contracts của phân hệ đích ở tầng ứng dụng.");
            foreach (var fk in crossModule)
            {
                var parent = model.Find(fk.Parent)!;
                w.Line($"//   {fk.Field} → [{parent.Schema}].[{parent.Name}] ({parent.Module})");
                if (fk.Field != "Company_ID") w.Line($"builder.HasIndex(x => x.{plan.ByField(fk.Field)!.Name});");
            }
        }

        // Liên kết đa loại và khóa chống trùng.
        foreach (var typeField in plan.Declared.Where(p => p.Field.Name.EndsWith("_Source_Type") || p.Field.Name.EndsWith("_Resource_Type")))
        {
            var idField = plan.ByField(typeField.Field.Name[..^"_Type".Length] + "_ID");
            if (idField is null) continue;
            w.Line().Line("// Liên kết đa loại: không FK, index ghép (AGENTS.md quy tắc 11).");
            w.Line($"builder.HasIndex(x => new {{ x.{typeField.Name}, x.{idField.Name} }});");
        }
        foreach (var dedup in plan.Declared.Where(p => p.Field.Name.EndsWith("_Deduplication_Key")))
            w.Line().Line($"builder.HasIndex(x => x.{dedup.Name}).IsUnique().HasFilter(\"[{dedup.Field.Name}] IS NOT NULL\");");

        w.Line().Line("ConfigureCustom(builder);");
        w.Close().Line();
        w.Doc("Cấu hình viết tay (index lọc, Ignore thuộc tính tính toán…) trong partial class cùng tên.");
        w.Line($"partial void ConfigureCustom(EntityTypeBuilder<{c}> builder);");
        w.Close();
        return w.ToString();
    }

    public static string Dto(EntityPlan plan, TargetConfig target)
    {
        var parameters = DtoMembers(plan).Select(m => m.Parameter).ToList();
        var w = new CodeWriter().Header();
        if (plan.Declared.Any(p => p.SensitivePermission is not null)) w.Line("using System.Text.Json.Serialization;");
        if (plan.HasRowVersion) w.Line("using Ems.SharedKernel.Contracts;");
        w.Line().Line($"namespace {target.Namespace}.Contracts;").Line();
        w.Doc($"Bản đọc của [{plan.Entity.Schema}].[{plan.Entity.Name}] – {plan.Entity.Purpose}.");
        w.Line($"public sealed record {plan.ClassName}Dto(");
        w.Indent();
        for (var i = 0; i < parameters.Count; i++)
            w.Line(parameters[i] + (i < parameters.Count - 1 ? "," : plan.HasRowVersion ? ") : IVersionedDto;" : ");"));
        w.Outdent();
        return w.ToString();
    }

    public static string Mapping(EntityPlan plan, TargetConfig target)
    {
        var c = plan.ClassName;
        var arguments = DtoMembers(plan).Select(m => m.Argument).ToList();
        var w = new CodeWriter().Header();
        w.Line("using System.Linq.Expressions;");
        w.Line($"using {target.Namespace}.Contracts;");
        w.Line($"using {target.Namespace}.Domain;").Line();
        w.Line($"namespace {target.Namespace}.Application;").Line();
        w.Doc("Biểu thức chiếu entity → DTO: dùng trong truy vấn EF (Select) và cho đối tượng đã tải (ToDto).");
        w.Line($"internal static partial class {c}Mappings").Open();
        w.Line($"public static readonly Expression<Func<{c}, {c}Dto>> Projection = x => new {c}Dto(");
        w.Indent();
        for (var i = 0; i < arguments.Count; i++) w.Line(arguments[i] + (i < arguments.Count - 1 ? "," : ");"));
        w.Outdent().Line();
        w.Line($"private static readonly Func<{c}, {c}Dto> Compiled = Projection.Compile();").Line();
        w.Line($"public static {c}Dto ToDto(this {c} entity) => Compiled(entity);");
        w.Close();
        return w.ToString();
    }

    private static IEnumerable<(string Parameter, string Argument)> DtoMembers(EntityPlan plan)
    {
        yield return ("Guid Id", "x.Id");
        foreach (var p in plan.Declared.Where(p => !p.IsInternal))
        {
            var type = p.IsEnum ? "string" + (p.Nullable ? "?" : string.Empty) : p.DeclaredType;
            var argument = !p.IsEnum ? $"x.{p.Name}"
                : p.Nullable ? $"x.{p.Name}.HasValue ? x.{p.Name}.Value.ToString() : null"
                : $"x.{p.Name}.ToString()";
            var attribute = p.SensitivePermission is null ? string.Empty
                : "[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ";
            yield return ($"{attribute}{type} {p.Name}", argument);
        }
        yield return ("DateTimeOffset CreatedAt", "x.CreatedAt");
        if (plan.HasUpdated) yield return ("DateTimeOffset? UpdatedAt", "x.UpdatedAt");
        if (plan.HasRowVersion) yield return ("string RowVersion", "Convert.ToBase64String(x.RowVersion)");
    }

    private static string Facets(PropertyPlan p)
    {
        if (p.IsEnum)
            return $".HasConversion<string>().HasMaxLength({p.Type.Length ?? 30})" + (p.Field.Required ? ".IsRequired()" : string.Empty);
        if (p.Type.IsString)
            return (p.Type.IsMax ? string.Empty : $".HasMaxLength({p.Type.Length})")
                   + (p.Type.IsFixedLength ? ".IsFixedLength()" : string.Empty)
                   + (p.Type.IsAnsi ? ".IsUnicode(false)" : string.Empty)
                   + (p.Field.Required ? ".IsRequired()" : string.Empty);
        return p.Type.Name switch
        {
            "decimal" or "numeric" => $".HasPrecision({p.Type.Precision}, {p.Type.Scale})",
            "time" => $".HasPrecision({p.Type.Precision})",
            "rowversion" => ".IsRowVersion()",
            _ => string.Empty,
        };
    }

    private static string Describe(PropertyPlan p)
    {
        var parts = new List<string> { p.Field.Name, p.Field.SqlType, p.Field.Required ? "bắt buộc" : "không bắt buộc" };
        if (p.Field.Key.Length > 0) parts.Add(p.Field.Key);
        if (p.Field.Reference.Length > 0) parts.Add($"→ {p.Field.Reference}");
        if (p.SensitivePermission is not null) parts.Add($"nhạy cảm, cần quyền {p.SensitivePermission}");
        if (p.IsInternal) parts.Add("nội bộ, không có trong DTO");
        return string.Join(" · ", parts) + ". " + p.Field.Meaning;
    }
}
