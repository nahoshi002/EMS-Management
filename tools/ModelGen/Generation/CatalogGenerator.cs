using Ems.Tools.ModelGen.Config;
using Ems.Tools.ModelGen.Model;

namespace Ems.Tools.ModelGen.Generation;

/// <summary>
/// Danh mục bảng/trường tiếng Việt cho công cụ quản trị dữ liệu (chốt 2026-11-28): mục đích bảng, ý nghĩa trường, bảng tham chiếu,
/// quyền nhạy cảm (sensitiveFields) và trường nội bộ (internalFields). Gồm cả bảng viết tay (ORG/IAM) và bảng mở rộng.
/// </summary>
internal static class CatalogGenerator
{
    public const string Path = "src/BuildingBlocks/Ems.BuildingBlocks.Application/DataCorrection/Generated/ModelCatalog.g.cs";

    public static string Generate(DataModel model, ModelGenConfig config)
    {
        var w = new CodeWriter().Header();
        w.Line("namespace Ems.BuildingBlocks.Application.DataCorrection;").Line();
        w.Doc("Mục đích bảng và ý nghĩa trường theo sổ 06 + bảng mở rộng; khóa = \"Schema.Bảng\" và tên cột SQL.");
        w.Line("public static partial class ModelCatalog").Open();
        w.Line("public static readonly IReadOnlyDictionary<string, CatalogTable> Tables = new Dictionary<string, CatalogTable>(StringComparer.OrdinalIgnoreCase)").Open();
        foreach (var entity in model.Entities.OrderBy(e => e.Schema, StringComparer.Ordinal).ThenBy(e => e.Name, StringComparer.Ordinal))
        {
            w.Line($"[{Lit(entity.Schema + "." + entity.Name)}] = new({Lit(entity.Module)}, {Lit(entity.Purpose)}, {(entity.IsExtension ? "true" : "false")}, new Dictionary<string, CatalogField>(StringComparer.OrdinalIgnoreCase)").Open();
            foreach (var field in entity.Fields)
            {
                var key = $"{entity.Name}.{field.Name}";
                config.SensitiveFields.TryGetValue(key, out var sensitive);
                var reference = field.Reference.Length > 0 ? Lit(field.Reference) : "null";
                w.Line($"[{Lit(field.Name)}] = new({Lit(field.Meaning)}, {reference}, {(sensitive is null ? "null" : Lit(sensitive))}, {(config.InternalFields.Contains(key) ? "true" : "false")}),");
            }
            w.Close("),");
        }
        w.Close(";");
        w.Close();
        return w.ToString();
    }

    private static string Lit(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ") + "\"";
}
