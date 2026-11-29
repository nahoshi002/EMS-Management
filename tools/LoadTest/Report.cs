using System.Globalization;
using System.Text;

namespace Ems.Tools.LoadTest;

public static class Stats
{
    /// <summary>Phân vị theo phương pháp nearest-rank (P95 = giá trị mà 95 % mẫu không vượt quá).</summary>
    public static double Percentile(IEnumerable<double> values, double percentile)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 0) return 0;
        var rank = (int)Math.Ceiling(percentile / 100.0 * sorted.Length);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)];
    }
}

public sealed record Targets(double ReadP95Ms = 2000, double WriteP95Ms = 3000, double MaxErrorRate = 0.01);

public sealed record OpSummary(string Op, OpKind Kind, int Count, int Errors, double P50, double P95, double P99, double Max);

/// <summary>Báo cáo NFR-PERF-001 (UAT-155): P50/P95/P99 theo API, P95 gộp đọc/ghi so với ngưỡng, tỷ lệ lỗi, thông lượng; xuất Markdown + CSV.</summary>
public sealed class Report(IReadOnlyCollection<Sample> all, WorkloadOptions options, Targets targets, SeedState seed, string environment)
{
    private readonly IReadOnlyList<Sample> _steady = all.Where(s => s.AtSeconds >= options.RampUp.TotalSeconds).ToList();

    public IReadOnlyList<OpSummary> ByOperation() => _steady.GroupBy(s => (s.Op, s.Kind)).Select(g =>
    {
        var ms = g.Select(s => s.Ms).ToList();
        return new OpSummary(g.Key.Op, g.Key.Kind, g.Count(), g.Count(s => s.Failed), Stats.Percentile(ms, 50), Stats.Percentile(ms, 95),
            Stats.Percentile(ms, 99), ms.Count == 0 ? 0 : ms.Max());
    }).OrderBy(o => o.Kind).ThenByDescending(o => o.Count).ToList();

    public double P95(OpKind kind) => Stats.Percentile(_steady.Where(s => s.Kind == kind && s.Status != 0).Select(s => s.Ms), 95);

    public double ErrorRate => _steady.Count == 0 ? 0 : (double)_steady.Count(s => s.Failed) / _steady.Count;

    public bool Passed => _steady.Count > 0 && P95(OpKind.Read) <= targets.ReadP95Ms && P95(OpKind.Write) <= targets.WriteP95Ms && ErrorRate <= targets.MaxErrorRate;

    public string Markdown()
    {
        var c = CultureInfo.InvariantCulture;
        var reads = _steady.Count(s => s.Kind == OpKind.Read);
        var writes = _steady.Count(s => s.Kind == OpKind.Write);
        var sb = new StringBuilder();
        sb.AppendLine("# Kết quả kiểm thử tải NFR-PERF-001");
        sb.AppendLine();
        sb.AppendLine($"- Môi trường: {environment}");
        sb.AppendLine($"- Thời điểm: {DateTimeOffset.Now:dd/MM/yyyy HH:mm} (giờ máy chạy); dữ liệu chuẩn: {seed.ScaleName}, sinh lúc {seed.SeededAt.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy HH:mm}");
        sb.AppendLine($"- Tải: {options.Users} người dùng đồng thời, khởi động dần {options.RampUp.TotalMinutes:0.#} phút, đo {options.Duration.TotalMinutes:0.#} phút, nghỉ giữa thao tác {options.ThinkMinMs}–{options.ThinkMaxMs} ms");
        sb.AppendLine($"- Số yêu cầu (sau khởi động): {_steady.Count:N0} – đọc {reads:N0} ({Pct(reads)}), ghi {writes:N0} ({Pct(writes)}); thông lượng {_steady.Count / Math.Max(1, options.Duration.TotalSeconds):0.0} yêu cầu/giây");
        sb.AppendLine();
        sb.AppendLine("| Chỉ tiêu | Ngưỡng | Đo được | Kết quả |");
        sb.AppendLine("| --- | --- | --- | --- |");
        sb.AppendLine($"| P95 API đọc | ≤ {targets.ReadP95Ms:0} ms | {P95(OpKind.Read).ToString("0", c)} ms | {Mark(P95(OpKind.Read) <= targets.ReadP95Ms)} |");
        sb.AppendLine($"| P95 API ghi | ≤ {targets.WriteP95Ms:0} ms | {P95(OpKind.Write).ToString("0", c)} ms | {Mark(P95(OpKind.Write) <= targets.WriteP95Ms)} |");
        sb.AppendLine($"| Tỷ lệ lỗi (5xx, quá thời gian, 4xx ngoài 409) | ≤ {targets.MaxErrorRate:P0} | {ErrorRate:P2} | {Mark(ErrorRate <= targets.MaxErrorRate)} |");
        sb.AppendLine();
        sb.AppendLine($"**Kết luận: {(Passed ? "ĐẠT" : "CHƯA ĐẠT")}** (loại trừ xuất tệp và gửi email theo NFR-PERF-001).");
        sb.AppendLine();
        sb.AppendLine("## Theo API (ms)");
        sb.AppendLine();
        sb.AppendLine("| Loại | API | Số lần | Lỗi | P50 | P95 | P99 | Lớn nhất |");
        sb.AppendLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var o in ByOperation())
            sb.AppendLine($"| {(o.Kind == OpKind.Read ? "Đọc" : "Ghi")} | `{o.Op}` | {o.Count:N0} | {o.Errors} | {o.P50:0} | {o.P95:0} | {o.P99:0} | {o.Max:0} |");
        var statuses = _steady.Where(s => s.Failed).GroupBy(s => (s.Op, s.Status)).OrderByDescending(g => g.Count()).Take(15).ToList();
        if (statuses.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Lỗi theo API và mã HTTP");
            sb.AppendLine();
            foreach (var g in statuses) sb.AppendLine($"- `{g.Key.Op}` → {(g.Key.Status == 0 ? "lỗi kết nối/quá thời gian" : $"HTTP {g.Key.Status}")}: {g.Count()} lần");
        }
        return sb.ToString();

        string Pct(int n) => _steady.Count == 0 ? "0 %" : $"{100.0 * n / _steady.Count:0} %";
        static string Mark(bool ok) => ok ? "Đạt" : "**Không đạt**";
    }

    public string Csv()
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("op,kind,status,ms,at_seconds\n");
        foreach (var s in all.OrderBy(s => s.AtSeconds))
            sb.Append('"').Append(s.Op.Replace("\"", "'")).Append("\",").Append(s.Kind).Append(',').Append(s.Status).Append(',')
                .Append(s.Ms.ToString("0.0", c)).Append(',').Append(s.AtSeconds.ToString("0.0", c)).Append('\n');
        return sb.ToString();
    }
}
