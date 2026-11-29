using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Ems.Tools.LoadTest;

public enum OpKind { Read, Write }

/// <summary>Một mẫu đo: thao tác, loại đọc/ghi, mã HTTP, thời gian, thời điểm (giây từ lúc bắt đầu).</summary>
public sealed record Sample(string Op, OpKind Kind, int Status, double Ms, double AtSeconds)
{
    /// <summary>Lỗi = 5xx, lỗi kết nối/quá thời gian (0) hoặc 4xx ngoài dự kiến (409 trùng lịch/trạng thái vẫn là phản hồi hợp lệ của nghiệp vụ).</summary>
    public bool Failed => Status == 0 || Status >= 500 || (Status >= 400 && Status != 409);
}

public sealed record WorkloadOptions(int Users, TimeSpan Duration, TimeSpan RampUp, int ThinkMinMs, int ThinkMaxMs);

/// <summary>
/// Người dùng ảo (chốt 2026-11-15): 80 % nhân viên, 20 % trưởng khoa; hỗn hợp ≈70 % đọc / 30 % ghi, loại trừ xuất tệp và gửi email (NFR-PERF-001).
/// Mỗi người: đăng nhập Dev-Token, lặp chọn thao tác theo trọng số, nghỉ (think time) ngẫu nhiên giữa hai thao tác.
/// </summary>
public sealed class Workload(EmsClient api, SeedState seed, WorkloadOptions options, TextWriter log)
{
    private readonly ConcurrentBag<Sample> _samples = [];
    private readonly Stopwatch _clock = new();

    private sealed record Op(string Name, int Weight, bool Staff, bool Manager, Func<User, Task> Run);

    private sealed class User(string login, Guid employeeId, int index, string token, bool manager)
    {
        public string Login { get; } = login;
        public Guid EmployeeId { get; } = employeeId;
        public int Index { get; } = index;
        public string Token { get; } = token;
        public bool Manager { get; } = manager;
        public int Iteration { get; set; }
        public int Leaves { get; set; }
        public Random Random { get; } = new(index * 7919 + 17);
    }

    public IReadOnlyCollection<Sample> Samples => _samples;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var logins = Enumerable.Range(0, options.Users)
            .Select(i => i % 5 == 4 && seed.ManagerLogins.Count > 0
                ? (Login: seed.ManagerLogins[i / 5 % seed.ManagerLogins.Count], Manager: true)
                : (Login: seed.StaffLogins[i % seed.StaffLogins.Count], Manager: false))
            .ToList();
        var ops = Operations();
        var end = DateTime.UtcNow + options.RampUp + options.Duration;
        _clock.Start();
        var tasks = logins.Select(async (l, i) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(options.RampUp.TotalMilliseconds * i / Math.Max(1, logins.Count)), cancellationToken);
            var token = await api.TokenAsync(seed.CompanyCode, l.Login);
            var user = new User(l.Login, seed.EmployeeOfLogin[l.Login], i, token, l.Manager);
            var mine = ops.Where(o => l.Manager ? o.Manager : o.Staff).ToList();
            var total = mine.Sum(o => o.Weight);
            while (DateTime.UtcNow < end && !cancellationToken.IsCancellationRequested)
            {
                var pick = user.Random.Next(total);
                var op = mine.First(o => (pick -= o.Weight) < 0);
                user.Iteration++;
                try { await op.Run(user); }
                catch (Exception ex) when (ex is not OperationCanceledException) { Record(op.Name, OpKind.Read, 0, 0); log.WriteLine($"  ! {op.Name}: {ex.Message}"); }
                await Task.Delay(user.Random.Next(options.ThinkMinMs, options.ThinkMaxMs + 1), cancellationToken).ContinueWith(_ => { });
            }
        }).ToList();
        var progress = Task.Run(async () =>
        {
            while (!tasks.All(t => t.IsCompleted))
            {
                await Task.Delay(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
                var recent = _samples.Where(s => s.AtSeconds > _clock.Elapsed.TotalSeconds - 30).ToList();
                if (recent.Count == 0) continue;
                log.WriteLine($"  [{_clock.Elapsed:hh\\:mm\\:ss}] {recent.Count / 30.0:0.0} yêu cầu/giây, P95 30 giây gần nhất {Stats.Percentile(recent.Select(s => s.Ms), 95):0} ms, lỗi {recent.Count(s => s.Failed)}");
            }
        }, CancellationToken.None);
        await Task.WhenAll(tasks);
        await progress;
    }

    private async Task<ApiResult> Call(string op, OpKind kind, Func<Task<ApiResult>> call)
    {
        var r = await call();
        Record(op, kind, r.Status, r.Elapsed.TotalMilliseconds);
        return r;
    }

    private void Record(string op, OpKind kind, int status, double ms) => _samples.Add(new Sample(op, kind, status, ms, _clock.Elapsed.TotalSeconds));

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd");

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private IReadOnlyList<Op> Operations() =>
    [
        // ---- Đọc ----
        new("Trang chủ (Me/Dashboard)", 10, true, true, u => Call("GET /Me/Dashboard", OpKind.Read, () => api.GetAsync("/Me/Dashboard", u.Token))),
        new("Thông báo", 8, true, true, u => Call("GET /Notification", OpKind.Read, () => api.GetAsync("/Notification?Page_Size=20", u.Token))),
        new("Lượt chấm của tôi", 6, true, false, u => Call("GET /Mobile_Punch/Mine", OpKind.Read, () => api.GetAsync("/Mobile_Punch/Mine", u.Token))),
        new("Lịch ca của tôi", 5, true, false, u => Call("GET /Shift_Assignment", OpKind.Read, () =>
            api.GetAsync($"/Shift_Assignment?Employee_ID={u.EmployeeId}&From={Day(Today)}&To={Day(Today.AddDays(13))}", u.Token))),
        new("Bảng công tháng của tôi", 5, true, false, u => Call("GET /Attendance (của tôi)", OpKind.Read, () =>
            api.GetAsync($"/Attendance?Employee_ID={u.EmployeeId}&From={Day(Today.AddDays(-30))}&To={Day(Today)}&Page_Size=50", u.Token))),
        new("Đơn nghỉ của tôi", 3, true, false, u => Call("GET /Leave_Request", OpKind.Read, () =>
            api.GetAsync($"/Leave_Request?Employee_ID={u.EmployeeId}&Page_Size=20", u.Token))),
        new("Văn bản cần đọc", 4, true, false, u => Call("GET /Document_Read_Requirement/Mine", OpKind.Read, () => api.GetAsync("/Document_Read_Requirement/Mine", u.Token))),
        new("Sổ văn bản (tìm)", 5, true, true, u => Call("GET /Document_Registry", OpKind.Read, () =>
            api.GetAsync($"/Document_Registry?Page_Size=20&Search=thử tải {u.Random.Next(1, 50):00}", u.Token))),
        new("Danh mục thiết bị (tìm)", 5, true, true, u => Call("GET /Equipment", OpKind.Read, () =>
            api.GetAsync($"/Equipment?Page_Size=20&Search=LT-TB0{u.Random.Next(0, 5)}", u.Token))),
        new("Danh sách nhân viên (tìm)", 6, false, true, u => Call("GET /Employee", OpKind.Read, () =>
            api.GetAsync($"/Employee?Page_Size=20&Search=LT0{u.Random.Next(0, 10)}", u.Token))),
        new("Hộp việc duyệt", 8, false, true, u => Call("GET /Workflow_Task", OpKind.Read, () => api.GetAsync("/Workflow_Task?Status=Pending", u.Token))),
        new("Bảng công toàn khoa", 4, false, true, u => Call("GET /Attendance (đơn vị)", OpKind.Read, () =>
            api.GetAsync($"/Attendance?From={Day(Today.AddDays(-7))}&To={Day(Today)}&Page_Size=50", u.Token))),
        new("Khách hàng", 3, false, true, u => Call("GET /Customer", OpKind.Read, () => api.GetAsync("/Customer?Page_Size=20", u.Token))),
        new("Hồ sơ khiếu nại", 3, false, true, u => Call("GET /Case", OpKind.Read, () => api.GetAsync("/Case?Page_Size=20", u.Token))),
        new("Chấm công điện thoại chờ duyệt", 2, false, true, u => Call("GET /Mobile_Punch (chờ duyệt)", OpKind.Read, () =>
            api.GetAsync("/Mobile_Punch?Pending_Only=true", u.Token))),

        // ---- Ghi ----
        new("Chấm công GPS", 8, true, false, u => Call("POST /Mobile_Punch", OpKind.Write, () => api.PostAsync("/Mobile_Punch", u.Token, new
        {
            clientEventId = Guid.NewGuid().ToString(), clientTime = DateTimeOffset.UtcNow, latitude = seed.GeofenceLatitude + (decimal)(u.Random.NextDouble() * 0.001),
            longitude = seed.GeofenceLongitude, accuracyMeters = 15, isMocked = false, deviceInfo = "LoadTest",
        }))),
        new("Đơn nghỉ: tạo + trình", 3, true, false, async u =>
        {
            var day = Today.AddDays(70 + u.Leaves++ % 330); // mỗi đơn một ngày khác (không chồng ngày nghỉ), trong lịch ca 12 tháng tới của người dùng ảo
            var created = await Call("POST /Leave_Request", OpKind.Write, () => api.PostAsync("/Leave_Request", u.Token, new
            {
                employeeId = u.EmployeeId, type = "Unpaid", startAt = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)),
                endAt = new DateTimeOffset(day.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)), reason = "Thử tải",
            }));
            if (created.Ok) await Call("POST /Leave_Request/{id}/Submit", OpKind.Write, () => api.PostAsync($"/Leave_Request/{created.Json.Id()}/Submit", u.Token));
        }),
        new("Đặt lịch thiết bị + hủy", 3, true, false, async u =>
        {
            if (seed.EligibleEquipmentIds.Count == 0) return;
            var equipment = seed.EligibleEquipmentIds[u.Index % seed.EligibleEquipmentIds.Count];
            var day = new DateOnly(Today.Year + 1, 3, 1).AddDays(u.Iteration % 600);
            var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(8, 0)), TimeSpan.FromHours(7)).AddMinutes(30 * (u.Iteration % 16));
            var booked = await Call("POST /Equipment_Booking", OpKind.Write, () =>
                api.PostAsync("/Equipment_Booking", u.Token, new { equipmentId = equipment, startAt = start, endAt = start.AddMinutes(30) }));
            if (booked.Ok && booked.Body?["booking"] is JsonNode b)
                await Call("POST /Equipment_Booking/{id}/Cancel", OpKind.Write, () =>
                    api.PostAsync($"/Equipment_Booking/{b.Id()}/Cancel", u.Token, null, b.Str("rowVersion").Quote()));
        }),
        new("Xác nhận đã đọc", 3, true, false, u => seed.PublishedVersionIds.Count == 0 ? Task.CompletedTask
            : Call("POST /Document_Version/{id}/Read", OpKind.Write, () =>
                api.PostAsync($"/Document_Version/{seed.PublishedVersionIds[u.Random.Next(seed.PublishedVersionIds.Count)]}/Read", u.Token))),
        new("Đánh dấu thông báo đã đọc", 2, true, true, async u =>
        {
            var list = await Call("GET /Notification (chưa đọc)", OpKind.Read, () => api.GetAsync("/Notification?Unread_Only=true&Page_Size=5", u.Token));
            var first = list.Body.Items().FirstOrDefault();
            if (first is not null) await Call("POST /Notification/{id}/Read", OpKind.Write, () => api.PostAsync($"/Notification/{first.Id()}/Read", u.Token));
        }),
        new("Duyệt một việc", 6, false, true, async u =>
        {
            var queue = await Call("GET /Workflow_Task", OpKind.Read, () => api.GetAsync("/Workflow_Task?Status=Pending", u.Token));
            var items = queue.Body.Items();
            if (items.Count == 0) return;
            var task = items[u.Random.Next(Math.Min(items.Count, 20))];
            await Call("POST /Workflow_Task/{id}/Decide", OpKind.Write, () =>
                api.PostAsync($"/Workflow_Task/{task["task"]!.Id()}/Decide", u.Token, new { decision = "Approved", reason = (string?)null }));
        }),
    ];
}
