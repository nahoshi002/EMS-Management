// Máy chấm công ZKTeco giả lập để thử "kết nối máy qua IP" khi chưa có máy thật (chốt 2026-11-23).
//   dotnet run --project tools/TimeClockSimulator -- [--port 4370] [--serial SIM0001] [--key 123] [--pins NV0001,NV0002] [--legacy] [--bind 0.0.0.0]
// Mỗi PIN có lượt vào 07:30 và ra 17:00 của 3 ngày gần nhất; mỗi phút thêm một lượt mới cho PIN đầu tiên (để thử "Đồng bộ ngay").
// Trên EMS: Chấm công → Máy chấm công → Thêm máy → IP 127.0.0.1, cổng như trên → Tìm máy.
using System.Net;
using System.Text;
using Ems.Tools.TimeClockSimulator;

Console.OutputEncoding = Encoding.UTF8; // dòng "nghe ở …" đọc được khi chuyển hướng đầu ra (E2E)
var options = args.Select((a, i) => (a, i)).Where(x => x.a.StartsWith("--")).ToDictionary(
    x => x.a[2..], x => x.i + 1 < args.Length && !args[x.i + 1].StartsWith("--") ? args[x.i + 1] : "true");
var port = int.Parse(options.GetValueOrDefault("port", "4370"));
var serial = options.GetValueOrDefault("serial", "SIM0001");
int? key = options.TryGetValue("key", out var k) ? int.Parse(k) : null;
var pins = options.GetValueOrDefault("pins", "NV0001,NV0002").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var bind = options.TryGetValue("bind", out var b) ? IPAddress.Parse(b) : IPAddress.Loopback;

await using var device = new ZkDeviceSimulator(serial, key, port, options.ContainsKey("legacy"), bind);
var today = DateTime.Now.Date;
foreach (var pin in pins)
    for (var day = 2; day >= 0; day--)
    {
        device.Add(new SimulatedPunch(pin, today.AddDays(-day).AddHours(7.5), 0));
        if (day > 0) device.Add(new SimulatedPunch(pin, today.AddDays(-day).AddHours(17), 1));
    }
Console.WriteLine($"Máy giả lập {serial} nghe ở {bind}:{device.Port}{(key is null ? "" : $" (mật khẩu kết nối {key})")} – PIN: {string.Join(", ", pins)}. Ctrl+C để dừng.");

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    while (!stop.IsCancellationRequested)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), stop.Token);
        var now = DateTime.Now;
        device.Add(new SimulatedPunch(pins[0], new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second)));
        Console.WriteLine($"{now:HH:mm:ss} thêm lượt cho {pins[0]} (đã có {device.Sessions} phiên kết nối).");
    }
}
catch (OperationCanceledException)
{
    // dừng
}
