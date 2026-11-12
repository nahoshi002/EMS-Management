using System.Text;
using System.Text.Json;

namespace Ems.Tools.ModelGen.Model;

/// <summary>Một trường trong sổ 06 (Model_Data_Excerpt.json → fields[]).</summary>
public sealed record FieldDef(string Entity, string Name, string SqlType, bool Required, string Key, string Reference, string Meaning)
{
    public bool IsPrimaryKey => Key == "PK";
    public bool IsForeignKey => Key == "FK";
    public bool IsScopedUnique => Key.StartsWith("UK", StringComparison.Ordinal);
    public bool IsConcurrency => Key == "Concurrency";
}

/// <summary>Một thực thể (Model_Data_Excerpt.json → entities[]). <paramref name="Extension"/> ≠ null: bảng mở rộng ngoài sổ 06 (căn cứ quyết định).</summary>
public sealed record EntityDef(string Module, string Schema, string Name, string Purpose, IReadOnlyList<FieldDef> Fields, string? Extension = null)
{
    public bool IsExtension => Extension is not null;
}

/// <summary>Một dòng Quan_he_khoa_ngoai.csv (hoặc FK của bảng mở rộng).</summary>
public sealed record ForeignKeyDef(string Child, string Field, string Parent, string ParentField, bool Required, string Scope, bool IsExtension = false)
{
    public const string BusinessScope = "Nghiệp vụ";
    public const string CompanyScope = "Công ty";
    public const string AuditScope = "Audit";
}

public sealed class DataModel
{
    private Dictionary<string, EntityDef>? _byName;

    public required IReadOnlyList<EntityDef> Entities { get; init; }
    public required IReadOnlyList<ForeignKeyDef> ForeignKeys { get; init; }

    public int FieldCount => Entities.Sum(e => e.Fields.Count);

    /// <summary>Số liệu riêng của sổ 06 (không gồm bảng mở rộng) – đối chiếu với "expected".</summary>
    public int WorkbookEntityCount => Entities.Count(e => !e.IsExtension);

    public int WorkbookFieldCount => Entities.Where(e => !e.IsExtension).Sum(e => e.Fields.Count);

    public int WorkbookForeignKeyCount => ForeignKeys.Count(f => !f.IsExtension);

    public EntityDef? Find(string name) =>
        (_byName ??= Entities.GroupBy(e => e.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal))
            .GetValueOrDefault(name);

    /// <summary>
    /// Mô hình sổ 06 + bảng mở rộng trong modelgen.json "extensions". Trường kỹ thuật thêm theo quy ước sổ 06:
    /// &lt;Bảng&gt;_ID (PK), Company_ID, &lt;Bảng&gt;_Created_At/_Created_By_User_ID/_Updated_At/_Updated_By_User_ID, &lt;Bảng&gt;_Row_Version.
    /// Gọi lại trên mô hình đã mở rộng không thêm lần hai.
    /// </summary>
    public DataModel WithExtensions(Config.ModelGenConfig config)
    {
        if (config.Extensions.Count == 0 || Entities.Any(e => e.IsExtension)) return this;
        var entities = Entities.ToList();
        var foreignKeys = ForeignKeys.ToList();
        foreach (var extension in config.Extensions)
        {
            var name = extension.Name;
            var fields = new List<FieldDef>
            {
                new(name, $"{name}_ID", "uniqueidentifier", true, "PK", "", "Định danh kỹ thuật không đổi"),
                new(name, "Company_ID", "uniqueidentifier", true, "FK", "Company", "Công ty sở hữu hoặc phạm vi dữ liệu"),
            };
            fields.AddRange(extension.Fields.Select(f => new FieldDef(name, f.Name, f.Type, f.Required, f.Key, f.Reference, f.Meaning)));
            fields.Add(new(name, $"{name}_Created_At", "datetimeoffset(7)", true, "", "", "Thời điểm tạo lưu UTC"));
            fields.Add(new(name, $"{name}_Created_By_User_ID", "uniqueidentifier", false, "FK", "User", "Người hoặc tài khoản dịch vụ tạo"));
            fields.Add(new(name, $"{name}_Updated_At", "datetimeoffset(7)", false, "", "", "Thời điểm cập nhật lưu UTC"));
            fields.Add(new(name, $"{name}_Updated_By_User_ID", "uniqueidentifier", false, "FK", "User", "Người cập nhật gần nhất"));
            fields.Add(new(name, $"{name}_Row_Version", "rowversion", true, "Concurrency", "", "Token đồng thời do SQL Server sinh"));
            entities.Add(new EntityDef(extension.Module, extension.Schema, name, extension.Purpose, fields, extension.Decision));

            // Chỉ trường dấu vết tự thêm là Audit; FK nghiệp vụ sang User (vd người đếm) vẫn là Nghiệp vụ như sổ 06.
            var auditFields = new HashSet<string> { $"{name}_Created_By_User_ID", $"{name}_Updated_By_User_ID" };
            foreach (var fk in fields.Where(f => f.IsForeignKey))
                foreignKeys.Add(new ForeignKeyDef(name, fk.Name, fk.Reference, $"{fk.Reference}_ID", fk.Required,
                    fk.Name == "Company_ID" ? ForeignKeyDef.CompanyScope : auditFields.Contains(fk.Name) ? ForeignKeyDef.AuditScope : ForeignKeyDef.BusinessScope,
                    IsExtension: true));
        }
        return new DataModel { Entities = entities, ForeignKeys = foreignKeys };
    }

    public static DataModel Load(string directory)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "Model_Data_Excerpt.json"), Encoding.UTF8));
        var root = document.RootElement;

        var fields = root.GetProperty("fields").EnumerateArray()
            .Select(f => new FieldDef(Text(f, "entity"), Text(f, "name"), Text(f, "type"),
                f.TryGetProperty("required", out var r) && r.ValueKind == JsonValueKind.True,
                Text(f, "key"), Text(f, "reference"), Text(f, "meaning")))
            .ToList();
        var fieldsByEntity = fields.GroupBy(f => f.Entity).ToDictionary(g => g.Key, g => (IReadOnlyList<FieldDef>)g.ToList());

        var entities = root.GetProperty("entities").EnumerateArray()
            .Select(e =>
            {
                var name = Text(e, "name");
                return new EntityDef(Text(e, "module"), Text(e, "schema"), name, Text(e, "purpose"),
                    fieldsByEntity.GetValueOrDefault(name) ?? []);
            })
            .ToList();

        var foreignKeys = Csv.Read(Path.Combine(directory, "Quan_he_khoa_ngoai.csv"))
            .Skip(1)
            .Where(row => row.Count >= 8)
            .Select(row => new ForeignKeyDef(row[0], row[1], row[2], row[3], row[4] == "Có", row[7]))
            .ToList();

        return new DataModel { Entities = entities, ForeignKeys = foreignKeys };
    }

    private static string Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : string.Empty;
}

internal static class Csv
{
    /// <summary>Đọc CSV UTF-8 có hỗ trợ trường trong ngoặc kép.</summary>
    public static IEnumerable<IReadOnlyList<string>> Read(string path)
    {
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cells = new List<string>();
            var current = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else current.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { cells.Add(current.ToString().Trim()); current.Clear(); }
                else current.Append(c);
            }
            cells.Add(current.ToString().Trim());
            yield return cells;
        }
    }
}
