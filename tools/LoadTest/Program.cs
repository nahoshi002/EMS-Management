// Kiểm thử tải NFR-PERF-001 / UAT-155 (chốt 2026-11-15). Cách dùng (xem tools/LoadTest/README.md):
//   dotnet run --project tools/LoadTest -- seed --api http://localhost:5080 [--scale medium|small] [--state loadtest-state.json]
//   dotnet run --project tools/LoadTest -- run  --api http://localhost:5080 [--users 50] [--minutes 30] [--ramp 2] [--out <thư mục>] [--env "mô tả"]
// CHỈ chạy trên CSDL kiểm thử riêng (dữ liệu LT…, tài khoản lt_*). Không chạy trên môi trường dùng thật.

using System.Diagnostics;
using System.Text;
using Ems.Tools.LoadTest;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length == 0 || args[0] is not ("seed" or "run"))
{
    Console.WriteLine("Lệnh: seed | run. Xem tools/LoadTest/README.md.");
    return 2;
}

string Opt(string name, string fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

var apiUrl = Opt("--api", "http://localhost:5080");
var statePath = Path.GetFullPath(Opt("--state", "loadtest-state.json"));
var company = Opt("--company", "NAH");
var users = int.Parse(Opt("--users", "50"));
using var http = EmsClient.CreateHttpClient(Math.Max(64, users * 2));
var api = new EmsClient(http, apiUrl);

try
{
    if (args[0] == "seed")
    {
        var scaleName = Opt("--scale", "medium");
        var watch = Stopwatch.StartNew();
        Console.WriteLine($"Sinh dữ liệu chuẩn '{scaleName}' qua {apiUrl} (cần API + Worker đang chạy, CSDL kiểm thử riêng)…");
        var state = await new Seeder(api, company, Opt("--admin", "admin"), Scale.Parse(scaleName), int.Parse(Opt("--parallel", "8")), Console.Out).RunAsync();
        state.ScaleName = scaleName;
        state.Save(statePath);
        Console.WriteLine($"Xong sau {watch.Elapsed:hh\\:mm\\:ss}. Trạng thái: {statePath}");
        return 0;
    }

    var seed = SeedState.Load(statePath);
    var options = new WorkloadOptions(users, TimeSpan.FromMinutes(double.Parse(Opt("--minutes", "30"), System.Globalization.CultureInfo.InvariantCulture)),
        TimeSpan.FromMinutes(double.Parse(Opt("--ramp", "2"), System.Globalization.CultureInfo.InvariantCulture)),
        int.Parse(Opt("--think-min", "1000")), int.Parse(Opt("--think-max", "3000")));
    Console.WriteLine($"Chạy tải: {options.Users} người dùng, khởi động {options.RampUp.TotalMinutes} phút, đo {options.Duration.TotalMinutes} phút → {apiUrl}");
    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
    var workload = new Workload(api, seed, options, Console.Out);
    await workload.RunAsync(cts.Token);

    var report = new Report(workload.Samples, options, new Targets(), seed, Opt("--env", $"{apiUrl} (máy {Environment.MachineName}, {Environment.ProcessorCount} CPU)"));
    var outDir = Path.GetFullPath(Opt("--out", Path.Combine("loadtest-results", DateTime.Now.ToString("yyyyMMdd-HHmm"))));
    Directory.CreateDirectory(outDir);
    await File.WriteAllTextAsync(Path.Combine(outDir, "report.md"), report.Markdown(), Encoding.UTF8);
    await File.WriteAllTextAsync(Path.Combine(outDir, "samples.csv"), report.Csv(), Encoding.UTF8);
    Console.WriteLine();
    Console.WriteLine(report.Markdown());
    Console.WriteLine($"Báo cáo: {outDir}");
    return report.Passed ? 0 : 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"LỖI: {ex.Message}");
    return 3;
}
