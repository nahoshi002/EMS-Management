using Ems.Tools.ModelGen.Config;

namespace Ems.Tools.ModelGen.Model;

/// <summary>Kiểm tra toàn bộ mô hình (SPEC.md "Kiểm tra khi sinh"). Lỗi ở thực thể được sinh mã là Error, còn lại là Warning.</summary>
public static class ModelValidator
{
    private static readonly HashSet<string> ReservedWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "User", "Case", "Order", "Group", "Key", "Index", "Table", "Transaction", "Plan", "Function", "File", "Rule",
        "Schema", "Session", "Status", "Value", "View", "Procedure", "Check", "Column", "Default", "Primary", "Public",
    };

    public static (List<string> Errors, List<string> Warnings) Validate(DataModel model, ModelGenConfig config)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (model.WorkbookEntityCount != config.Expected.Entities)
            errors.Add($"Số thực thể {model.WorkbookEntityCount} ≠ {config.Expected.Entities}.");
        if (model.WorkbookFieldCount != config.Expected.Fields)
            errors.Add($"Số trường {model.WorkbookFieldCount} ≠ {config.Expected.Fields}.");
        if (model.WorkbookForeignKeyCount != config.Expected.ForeignKeys)
            errors.Add($"Số FK {model.WorkbookForeignKeyCount} ≠ {config.Expected.ForeignKeys}.");

        foreach (var duplicate in model.Entities.GroupBy(e => e.Name).Where(g => g.Count() > 1))
            errors.Add($"Thực thể '{duplicate.Key}' bị khai báo nhiều lần (bảng mở rộng không được trùng tên bảng sổ 06).");

        foreach (var extension in model.Entities.Where(e => e.IsExtension))
        {
            if (string.IsNullOrWhiteSpace(extension.Extension))
                errors.Add($"Bảng mở rộng {extension.Name}: thiếu căn cứ quyết định (decision).");
            if (config.TargetOf(extension.Name) is null)
                errors.Add($"Bảng mở rộng {extension.Name}: chưa thuộc target nào.");
            foreach (var duplicate in extension.Fields.GroupBy(f => f.Name).Where(g => g.Count() > 1))
                errors.Add($"Bảng mở rộng {extension.Name}.{duplicate.Key}: trùng trường (trường kỹ thuật được thêm tự động, không khai báo lại).");
            foreach (var field in extension.Fields.Where(f => f.Name != "Company_ID" && f.Name != $"{extension.Name}_ID"
                                                              && !f.Name.StartsWith(extension.Name + "_", StringComparison.Ordinal) && !f.IsForeignKey))
                errors.Add($"Bảng mở rộng {extension.Name}.{field.Name}: trường nghiệp vụ phải có tiền tố '{extension.Name}_' (quy ước sổ 06).");
        }

        foreach (var fk in model.ForeignKeys)
        {
            var child = model.Find(fk.Child);
            var parent = model.Find(fk.Parent);
            if (child is null || parent is null)
            {
                errors.Add($"FK {fk.Child}.{fk.Field} → {fk.Parent}: thực thể không tồn tại.");
                continue;
            }
            var field = child.Fields.FirstOrDefault(f => f.Name == fk.Field);
            if (field is null) errors.Add($"FK {fk.Child}.{fk.Field}: trường không tồn tại.");
            else if (!field.IsForeignKey || field.Reference != fk.Parent)
                errors.Add($"FK {fk.Child}.{fk.Field}: sổ 06 ghi khóa '{field.Key}' tham chiếu '{field.Reference}', CSV ghi '{fk.Parent}'.");
            if (parent.Fields.All(f => f.Name != fk.ParentField || !f.IsPrimaryKey))
                errors.Add($"FK {fk.Child}.{fk.Field}: {fk.Parent}.{fk.ParentField} không phải khóa chính.");
        }

        foreach (var entity in model.Entities)
        {
            var target = config.TargetOf(entity.Name);
            var sink = target is null ? warnings : errors;

            var keys = entity.Fields.Where(f => f.IsPrimaryKey).ToList();
            if (keys.Count != 1 || keys[0].Name != $"{entity.Name}_ID" || keys[0].SqlType != "uniqueidentifier")
                sink.Add($"{entity.Name}: cần đúng một khóa chính {entity.Name}_ID kiểu uniqueidentifier.");
            if (entity.Name != "Company" && entity.Fields.All(f => f.Name != "Company_ID"))
                errors.Add($"{entity.Name}: thiếu Company_ID.");
            if (ReservedWords.Contains(entity.Name))
                warnings.Add($"{entity.Name}: tên bảng trùng từ khóa T-SQL – luôn viết [{entity.Schema}].[{entity.Name}].");

            var problems = new List<string>();
            Planner.Plan(entity, config, problems);
            sink.AddRange(problems);

            if (target is not null && target.Schema != entity.Schema)
                errors.Add($"{entity.Name}: thuộc schema {entity.Schema}, target '{target.Module}' khai báo {target.Schema}.");
        }

        foreach (var target in config.Targets)
            foreach (var name in target.Entities.Where(n => model.Find(n) is null))
                errors.Add($"Target {target.Module}: thực thể '{name}' không có trong mô hình.");

        foreach (var key in config.StatusValues.Keys.Concat(config.SensitiveFields.Keys))
        {
            var parts = key.Split('.');
            if (parts.Length != 2 || model.Find(parts[0])?.Fields.Any(f => f.Name == parts[1]) != true)
                errors.Add($"Cấu hình tham chiếu trường không tồn tại: {key}.");
        }

        return (errors, warnings);
    }
}
