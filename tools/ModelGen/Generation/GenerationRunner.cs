using Ems.Tools.ModelGen.Config;
using Ems.Tools.ModelGen.Model;

namespace Ems.Tools.ModelGen.Generation;

public sealed record GeneratedFile(string RelativePath, string Content);

public sealed record GenerationOutput(IReadOnlyList<GeneratedFile> Files, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

public enum ChangeKind { Added, Changed, Unchanged, Removed }

public sealed record FileChange(string RelativePath, ChangeKind Kind);

public static class GenerationRunner
{
    /// <summary>Sinh toàn bộ tệp trong bộ nhớ. Cùng đầu vào → cùng kết quả (không có thời gian, thứ tự cố định).</summary>
    public static GenerationOutput Generate(DataModel model, ModelGenConfig config)
    {
        model = model.WithExtensions(config);
        var (errors, warnings) = ModelValidator.Validate(model, config);
        if (errors.Count > 0) return new GenerationOutput([], errors, warnings);

        var files = new List<GeneratedFile>();
        foreach (var target in config.Targets)
        {
            foreach (var name in target.Entities)
            {
                var plan = Planner.Plan(model.Find(name)!, config, []);
                var c = plan.ClassName;
                files.Add(new($"{target.ProjectDir("Domain")}/Generated/{c}.g.cs", Generators.Entity(plan, target)));
                files.Add(new($"{target.ProjectDir("Infrastructure")}/Persistence/Generated/{c}Configuration.g.cs",
                    Generators.Configuration(plan, target, model)));
                files.Add(new($"{target.ProjectDir("Contracts")}/Generated/{c}Dto.g.cs", Generators.Dto(plan, target)));
                files.Add(new($"{target.ProjectDir("Application")}/Generated/{c}Mappings.g.cs", Generators.Mapping(plan, target)));
            }
        }

        files.Add(new(CatalogGenerator.Path, CatalogGenerator.Generate(model, config)));
        return new GenerationOutput(files.OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToList(), errors, warnings);
    }

    /// <summary>So kết quả với đĩa: tệp mới, đổi, không đổi, và tệp .g.cs thừa trong thư mục Generated/.</summary>
    public static IReadOnlyList<FileChange> Compare(string root, GenerationOutput output, ModelGenConfig config)
    {
        var changes = new List<FileChange>();
        foreach (var file in output.Files)
        {
            var path = Path.Combine(root, file.RelativePath);
            changes.Add(new FileChange(file.RelativePath,
                !File.Exists(path) ? ChangeKind.Added
                : Normalize(File.ReadAllText(path)) == Normalize(file.Content) ? ChangeKind.Unchanged
                : ChangeKind.Changed));
        }

        var produced = output.Files.Select(f => f.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in config.Targets.SelectMany(t => t.GeneratedDirectories()))
        {
            var full = Path.Combine(root, directory);
            if (!Directory.Exists(full)) continue;
            foreach (var path in Directory.GetFiles(full, "*.g.cs"))
            {
                var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (!produced.Contains(relative)) changes.Add(new FileChange(relative, ChangeKind.Removed));
            }
        }

        return changes.OrderBy(c => c.RelativePath, StringComparer.Ordinal).ToList();
    }

    public static void Apply(string root, GenerationOutput output, IReadOnlyList<FileChange> changes)
    {
        var contents = output.Files.ToDictionary(f => f.RelativePath);
        foreach (var change in changes)
        {
            var path = Path.Combine(root, change.RelativePath);
            switch (change.Kind)
            {
                case ChangeKind.Added or ChangeKind.Changed:
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, contents[change.RelativePath].Content);
                    break;
                case ChangeKind.Removed:
                    File.Delete(path);
                    break;
            }
        }
    }

    public static string DiffReport(IReadOnlyList<FileChange> changes, GenerationOutput output)
    {
        var lines = new List<string> { "# ModelGen · báo cáo khác biệt", "" };
        foreach (var group in changes.Where(c => c.Kind != ChangeKind.Unchanged).GroupBy(c => c.Kind))
        {
            lines.Add($"## {group.Key} ({group.Count()})");
            lines.AddRange(group.Select(c => $"- `{c.RelativePath}`"));
            lines.Add("");
        }
        lines.Add($"Không đổi: {changes.Count(c => c.Kind == ChangeKind.Unchanged)} tệp.");
        lines.Add("");
        lines.Add($"## Cảnh báo mô hình ({output.Warnings.Count})");
        lines.AddRange(output.Warnings.Select(w => $"- {w}"));
        return string.Join('\n', lines) + "\n";
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");
}
