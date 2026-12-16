// NFR-DATA-002 / UAT-161: đối soát sau khi khôi phục – mọi khóa tệp trong CSDL phải có tệp trong kho tệp đã khôi phục và băm SHA-256 của nội dung khớp
// tên tệp (kho tệp ghi một lần, tên = băm – ADR-0005). Kèm số dòng từng bảng và mốc dữ liệu mới nhất (Audit_Log) để so với thời điểm khôi phục.
// Cách dùng:
//   dotnet run --project tools/RestoreCheck -- --connection "<chuỗi kết nối CSDL đã khôi phục>" --files <thư mục kho tệp đã khôi phục> [--out report.md]
// Chuỗi kết nối có mật khẩu: đặt trong biến môi trường RESTORECHECK_CONNECTION thay cho --connection (không lộ trên dòng lệnh).
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;

Console.OutputEncoding = Encoding.UTF8;
string? Opt(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
var connection = Opt("--connection") ?? Environment.GetEnvironmentVariable("RESTORECHECK_CONNECTION");
var files = Opt("--files");
if (connection is null || files is null)
{
    Console.WriteLine("Cần --connection (hoặc biến RESTORECHECK_CONNECTION) và --files. Xem tools/RestoreCheck/Program.cs.");
    return 2;
}

// Cột khóa tệp (sổ 06 + bảng mở rộng): mọi tệp người dùng tải lên đi qua Document_Version (gồm tệp hồ sơ khiếu nại, đính kèm email, minh chứng).
(string Table, string Column)[] keyColumns =
[
    ("[Document].[Document_Version]", "Document_Version_Storage_Key"),
    ("[Human_Resource].[Employee_Photo]", "Employee_Photo_Storage_Key"),
    ("[Platform].[Import_Batch]", "Import_Batch_Error_File_Key"),
];

var watch = Stopwatch.StartNew();
await using var db = new SqlConnection(connection);
await db.OpenAsync();
var report = new StringBuilder();
report.AppendLine("# Đối soát sau khôi phục (NFR-DATA-002)").AppendLine();
report.AppendLine($"- CSDL: `{db.DataSource}` / `{db.Database}`");
report.AppendLine($"- Kho tệp: `{Path.GetFullPath(files)}`");
report.AppendLine($"- Thời điểm kiểm: {DateTimeOffset.Now:dd/MM/yyyy HH:mm:ss zzz}").AppendLine();

var latest = await ScalarAsync("SELECT MAX([Audit_Log_Occurred_At]) FROM [Platform].[Audit_Log]");
report.AppendLine($"- Mốc dữ liệu mới nhất (Audit_Log): {latest ?? "(trống)"}").AppendLine();

var totalKeys = 0;
var missing = new List<string>();
var mismatched = new List<string>();
report.AppendLine("| Bảng | Số khóa tệp | Thiếu tệp | Sai băm |").AppendLine("| --- | ---: | ---: | ---: |");
foreach (var (table, column) in keyColumns)
{
    var keys = new List<string>();
    await using (var cmd = new SqlCommand($"SELECT DISTINCT [{column}] FROM {table} WHERE [{column}] IS NOT NULL", db))
    await using (var reader = await cmd.ExecuteReaderAsync())
        while (await reader.ReadAsync()) keys.Add(reader.GetString(0));
    int miss = 0, bad = 0;
    foreach (var key in keys)
    {
        var path = Path.Combine(files, key.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) { miss++; missing.Add($"{table}: {key}"); continue; }
        await using var stream = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
        if (!key.EndsWith(hash, StringComparison.Ordinal)) { bad++; mismatched.Add($"{table}: {key} (băm thực {hash})"); }
    }
    totalKeys += keys.Count;
    report.AppendLine($"| `{table}` | {keys.Count:N0} | {miss} | {bad} |");
}

report.AppendLine().AppendLine("## Số dòng theo bảng").AppendLine().AppendLine("| Bảng | Số dòng |").AppendLine("| --- | ---: |");
await using (var cmd = new SqlCommand(
    "SELECT s.name + '.' + t.name, SUM(p.rows) FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id " +
    "JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1) WHERE t.name NOT LIKE '__EFMigrationsHistory%' " +
    "GROUP BY s.name, t.name HAVING SUM(p.rows) > 0 ORDER BY s.name, t.name", db))
await using (var reader = await cmd.ExecuteReaderAsync())
    while (await reader.ReadAsync()) report.AppendLine($"| `{reader.GetString(0)}` | {reader.GetInt64(1):N0} |");

var ok = missing.Count == 0 && mismatched.Count == 0;
report.AppendLine().AppendLine($"**Kết luận: {(ok ? "KHỚP" : "KHÔNG KHỚP")}** – {totalKeys:N0} khóa tệp, thiếu {missing.Count}, sai băm {mismatched.Count}; kiểm trong {watch.Elapsed:mm\\:ss}.");
foreach (var m in missing.Take(50)) report.AppendLine($"- Thiếu: {m}");
foreach (var m in mismatched.Take(50)) report.AppendLine($"- Sai băm: {m}");

var text = report.ToString();
Console.WriteLine(text);
if (Opt("--out") is { } outPath) await File.WriteAllTextAsync(outPath, text, Encoding.UTF8);
return ok ? 0 : 1;

async Task<string?> ScalarAsync(string sql)
{
    await using var cmd = new SqlCommand(sql, db);
    return (await cmd.ExecuteScalarAsync())?.ToString();
}
