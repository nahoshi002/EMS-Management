using System.Text;
using Ems.Tools.ModelGen.Config;
using Ems.Tools.ModelGen.Generation;
using Ems.Tools.ModelGen.Model;

// Cách dùng (từ gốc repo):
//   dotnet run --project tools/ModelGen                  sinh lại mã vào các thư mục Generated/
//   dotnet run --project tools/ModelGen -- --check       chỉ kiểm tra mô hình, không ghi tệp
//   dotnet run --project tools/ModelGen -- --verify      CI: trả mã 1 nếu mã sinh trên đĩa khác kết quả sinh
//   Tùy chọn: --root <thư mục gốc>  --config <tệp cấu hình>  --verbose (in mọi cảnh báo)

Console.OutputEncoding = Encoding.UTF8;

try
{
    var root = Option("--root") ?? FindRepositoryRoot(Directory.GetCurrentDirectory());
    var config = ModelGenConfig.Load(Path.Combine(root, Option("--config") ?? "tools/ModelGen/modelgen.json"));
    var model = DataModel.Load(Path.Combine(root, config.ModelPath));
    var output = GenerationRunner.Generate(model, config);

    Console.WriteLine($"Mô hình: {model.Entities.Count} thực thể, {model.FieldCount} trường, {model.ForeignKeys.Count} FK" +
                      (config.Extensions.Count > 0 ? $" (+ {config.Extensions.Count} bảng mở rộng: {string.Join(", ", config.Extensions.Select(e => e.Name))})." : "."));
    Console.WriteLine($"Target: {string.Join(", ", config.Targets.Select(t => $"{t.Module} ({t.Entities.Count})"))}.");

    var verbose = args.Contains("--verbose");
    Console.WriteLine($"Cảnh báo: {output.Warnings.Count}" + (verbose || output.Warnings.Count == 0 ? string.Empty : " (thêm --verbose để xem)"));
    if (verbose) foreach (var warning in output.Warnings) Console.WriteLine($"  ! {warning}");

    if (output.Errors.Count > 0)
    {
        Console.Error.WriteLine($"Lỗi: {output.Errors.Count}");
        foreach (var error in output.Errors) Console.Error.WriteLine($"  x {error}");
        return 1;
    }

    if (args.Contains("--check"))
    {
        Console.WriteLine("Kiểm tra mô hình: đạt.");
        return 0;
    }

    var changes = GenerationRunner.Compare(root, output, config);
    foreach (var change in changes.Where(c => c.Kind != ChangeKind.Unchanged))
        Console.WriteLine($"  {change.Kind,-9} {change.RelativePath}");

    var pending = changes.Count(c => c.Kind != ChangeKind.Unchanged);
    if (args.Contains("--verify"))
    {
        Console.WriteLine(pending == 0 ? "Mã sinh khớp mô hình." : $"{pending} tệp khác kết quả sinh – chạy lại ModelGen.");
        return pending == 0 ? 0 : 1;
    }

    GenerationRunner.Apply(root, output, changes);
    var reportPath = Path.Combine(root, "tools/ModelGen/out/diff.md");
    Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
    File.WriteAllText(reportPath, GenerationRunner.DiffReport(changes, output));
    Console.WriteLine($"Đã ghi {pending} tệp thay đổi, {output.Files.Count} tệp sinh. Báo cáo: tools/ModelGen/out/diff.md");
    return 0;
}
catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Text.Json.JsonException or FormatException)
{
    Console.Error.WriteLine($"ModelGen lỗi: {ex.Message}");
    return 2;
}

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string FindRepositoryRoot(string start)
{
    for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        if (File.Exists(Path.Combine(directory.FullName, "EMS.sln"))) return directory.FullName;
    throw new InvalidOperationException("Không tìm thấy EMS.sln; chạy từ trong repo hoặc dùng --root.");
}
