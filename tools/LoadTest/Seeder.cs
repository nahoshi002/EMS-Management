using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ems.Tools.LoadTest;

/// <summary>Quy mô bộ dữ liệu chuẩn (chốt 2026-11-15: "cỡ bệnh viện vừa"). Small dùng để chạy thử nhanh công cụ.</summary>
public sealed record Scale(int Departments, int Employees, int Months, int Equipment, int EligibleEquipment, int Documents, int PublishedDocuments,
    int Customers, int Cases, int PendingLeaves, int Staff, int Managers)
{
    public static Scale Medium => new(20, 1000, 12, 500, 50, 5000, 100, 2000, 2000, 1000, 40, 10);

    public static Scale Small => new(5, 120, 2, 40, 10, 200, 20, 100, 100, 60, 8, 2);

    public static Scale Parse(string name) => name.ToLowerInvariant() switch
    {
        "medium" => Medium,
        "small" => Small,
        _ => throw new ArgumentException("--scale phải là medium hoặc small"),
    };
}

/// <summary>Kết quả sinh dữ liệu cần cho lúc chạy tải: tài khoản người dùng ảo, thiết bị đủ điều kiện, phiên bản văn bản cần đọc.</summary>
public sealed class SeedState
{
    public string CompanyCode { get; set; } = "NAH";
    public List<string> StaffLogins { get; set; } = [];
    public List<string> ManagerLogins { get; set; } = [];
    public Dictionary<string, Guid> EmployeeOfLogin { get; set; } = [];
    public List<Guid> EligibleEquipmentIds { get; set; } = [];
    public List<Guid> PublishedVersionIds { get; set; } = [];
    public decimal GeofenceLatitude { get; set; } = 16.4674m;
    public decimal GeofenceLongitude { get; set; } = 107.5905m;
    public DateTimeOffset SeededAt { get; set; }
    public string ScaleName { get; set; } = "";

    public static SeedState Load(string path) =>
        JsonSerializer.Deserialize<SeedState>(File.ReadAllText(path)) ?? throw new InvalidOperationException("Tệp trạng thái rỗng");

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
}

/// <summary>
/// Sinh bộ dữ liệu chuẩn QUA API (giữ đúng quy tắc nghiệp vụ, không ghi thẳng CSDL). Yêu cầu: API + Worker đang chạy (Worker áp kết quả duyệt SYS),
/// tài khoản quản trị bootstrap. Chỉ chạy trên CSDL thử riêng (vd EMS_LoadTest) – công cụ từ chối chạy lại khi đã có dữ liệu LT.
/// </summary>
public sealed class Seeder(EmsClient api, string companyCode, string adminLogin, Scale scale, int parallelism, TextWriter log)
{
    private const string Prefix = "LT";
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
    private string _admin = "";
    private string _seed = "";
    private string _approver = "";
    private Guid _approverUserId;
    private readonly SeedState _state = new();
    private readonly Random _random = new(20261115);

    public async Task<SeedState> RunAsync()
    {
        _state.CompanyCode = companyCode;
        _admin = await api.TokenAsync(companyCode, adminLogin);
        if ((await api.GetAsync($"/Role?Search={Prefix}_SEED", _admin)).Body.Items().Any(r => r["code"]?.GetValue<string>() == $"{Prefix}_SEED"))
            throw new InvalidOperationException("CSDL đã có dữ liệu kiểm thử tải (vai trò LT_SEED). Dùng CSDL mới hoặc chạy 'run' với tệp trạng thái cũ.");

        await Step("Vai trò và tài khoản kỹ thuật", AccountsAsync);
        await Step("Quy trình duyệt", WorkflowsAsync);
        var departments = await Step("Khoa/phòng", DepartmentsAsync);
        var employees = await Step("Nhân viên", () => EmployeesAsync(departments));
        await Step("Tài khoản người dùng ảo", () => VirtualUsersAsync(employees));
        await Step("Leave workflow (trưởng khoa duyệt)", LeaveWorkflowAsync);
        await Step("Ca, phân ca, lượt chấm công, kỳ công", () => AttendanceAsync(employees));
        await Step("Vùng chấm công GPS", GeofenceAsync);
        await Step("Thiết bị và giấy kiểm định", EquipmentAsync);
        await Step("Văn bản", () => DocumentsAsync(departments));
        await Step("Khách hàng và hồ sơ khiếu nại", () => CustomersAsync(employees));
        await Step("Đơn nghỉ chờ duyệt", () => PendingLeavesAsync(employees));
        _state.SeededAt = DateTimeOffset.UtcNow;
        return _state;
    }

    // ---------- Tài khoản ----------

    private async Task AccountsAsync()
    {
        var permissions = (await api.GetAsync("/Permission", _admin)).EnsureOk("Permission").Json.Items();
        var all = permissions.Select(p => (Id: p.Id(), Code: p.Str("code"))).ToList();
        var seedRole = await RoleAsync($"{Prefix}_SEED", "Kiểm thử tải – sinh dữ liệu", all.Select(p => (p.Id, "Assignment")));
        var approverRole = await RoleAsync($"{Prefix}_DUYET", "Kiểm thử tải – người duyệt", all.Where(p => p.Code == "SYS.WorkflowTask.Decide").Select(p => (p.Id, "Assignment")));
        await UserAsync("lt_seed", "Service", null, seedRole);
        _approverUserId = await UserAsync("lt_duyet", "Service", null, approverRole);
        _seed = await api.TokenAsync(companyCode, "lt_seed");
        _approver = await api.TokenAsync(companyCode, "lt_duyet");

        // Nhân viên: dữ liệu cá nhân theo Self; danh mục dùng chung theo phạm vi phân quyền (công ty).
        string[] staffSelf = ["TIME.MobilePunch.Use", "TIME.ShiftAssignment.Read", "TIME.Attendance.Read", "TIME.LeaveRequest.Read", "TIME.LeaveRequest.Create",
            "TIME.LeaveRequest.Submit"];
        string[] staffShared = ["AST.Equipment.Read", "AST.EquipmentBooking.Create", "DOC.Document.Read"];
        await RoleAsync($"{Prefix}_NV", "Kiểm thử tải – nhân viên",
            all.Where(p => staffSelf.Contains(p.Code)).Select(p => (p.Id, "Self")).Concat(all.Where(p => staffShared.Contains(p.Code)).Select(p => (p.Id, "Assignment"))));
        string[] manager = ["SYS.WorkflowTask.Decide", "TIME.MobilePunch.Review", "TIME.Attendance.Read", "TIME.LeaveRequest.Read", "TIME.ShiftAssignment.Read",
            "HR.Employee.Read", "AST.Equipment.Read", "DOC.Document.Read", "CRM.Customer.Read", "CASE.Case.Read"];
        await RoleAsync($"{Prefix}_TK", "Kiểm thử tải – trưởng khoa", all.Where(p => manager.Contains(p.Code)).Select(p => (p.Id, "Assignment")));
    }

    private async Task<Guid> RoleAsync(string code, string name, IEnumerable<(Guid Id, string Policy)> grants)
    {
        var role = (await api.PostAsync("/Role", _admin, new { code, name })).EnsureOk($"Role {code}").Json.Id();
        var body = new { permissions = grants.Select(g => new { permissionId = g.Id, scopePolicy = g.Policy }).ToList() };
        (await api.PutAsync($"/Role/{role}/Permissions", _admin, body)).EnsureOk($"Role {code} permissions");
        return role;
    }

    private async Task<Guid> UserAsync(string login, string type, Guid? employeeId, Guid roleId)
    {
        var user = (await api.PostAsync("/User", _admin, new { loginName = login, type, employeeId })).EnsureOk($"User {login}").Json.Id();
        (await api.PostAsync($"/User/{user}/Roles", _admin, new { roleId, scopeType = "Company" })).EnsureOk($"User {login} role");
        return user;
    }

    private async Task<Guid> RoleIdAsync(string code) =>
        (await api.GetAsync($"/Role?Search={code}", _admin)).Json.Items().First(r => r.Str("code") == code).Id();

    // ---------- Quy trình duyệt ----------

    private Task WorkflowsAsync() => Task.WhenAll(new[] { "Department", "Equipment", "Equipment_Certificate", "Document", "Customer" }
        .Select(type => WorkflowAsync(type, [_approverUserId])));

    private async Task WorkflowAsync(string type, IReadOnlyList<Guid> approvers)
    {
        foreach (var old in (await api.GetAsync($"/Workflow_Definition?Resource_Type={type}", _admin)).Json.Items().Where(d => d["status"]?.GetValue<string>() == "Active"))
            await api.PostAsync($"/Workflow_Definition/{old.Id()}/Deactivate", _admin, null, old.Str("rowVersion").Quote());
        var def = (await api.PostAsync("/Workflow_Definition", _admin, new { code = $"{Prefix}-{type}", name = $"Kiểm thử tải – duyệt {type}", resourceType = type }))
            .EnsureOk($"Workflow {type}").Json.Id();
        var version = (await api.PostAsync($"/Workflow_Definition/{def}/Versions", _admin, new
        {
            definition = new { steps = new[] { new { code = "DUYET", order = 1, approver = new { type = "Users", userIds = approvers } } } },
            effectiveFrom = DateTimeOffset.UtcNow.AddDays(-1),
        })).EnsureOk($"Workflow {type} version");
        (await api.PostAsync($"/Workflow_Version/{version.Json.Id()}/Activate", _admin, null, version.Json.Str("rowVersion").Quote())).EnsureOk($"Activate {type}");
    }

    private async Task LeaveWorkflowAsync()
    {
        var managers = new List<Guid>();
        foreach (var login in _state.ManagerLogins)
            managers.Add((await api.GetAsync($"/User?Search={login}", _admin)).Json.Items().First(u => u.Str("loginName") == login).Id());
        await WorkflowAsync("Leave_Request", managers);
    }

    /// <summary>Người duyệt kỹ thuật duyệt mọi việc của các hồ sơ đã trình, rồi chờ Worker áp kết quả.</summary>
    private async Task ApproveAllAsync(IReadOnlyCollection<Guid> resourceIds, Func<Guid, Task<bool>> isApplied)
    {
        var pending = resourceIds.ToHashSet();
        for (var round = 0; round < 120 && pending.Count > 0; round++)
        {
            var tasks = (await api.GetAsync("/Workflow_Task?Status=Pending", _approver)).Json.Items();
            var mine = tasks.Where(t => pending.Contains(t["resourceId"]!.GetValue<Guid>())).ToList();
            await Parallel.ForEachAsync(mine, Options, async (t, _) =>
                await api.PostAsync($"/Workflow_Task/{t["task"]!.Id()}/Decide", _approver, new { decision = "Approved", reason = (string?)null }));
            foreach (var t in mine) pending.Remove(t["resourceId"]!.GetValue<Guid>());
            if (mine.Count == 0) await Task.Delay(1000);
        }
        if (pending.Count > 0) throw new InvalidOperationException($"Còn {pending.Count} hồ sơ chưa có việc duyệt (kiểm tra quy trình/Worker).");
        foreach (var id in resourceIds)
        {
            var ok = false;
            for (var i = 0; i < 120 && !ok; i++)
            {
                ok = await isApplied(id);
                if (!ok) await Task.Delay(500);
            }
            if (!ok) throw new InvalidOperationException($"Hồ sơ {id} chưa được áp kết quả duyệt (Worker có đang chạy?).");
        }
    }

    // ---------- Tổ chức, nhân sự ----------

    private async Task<List<Guid>> DepartmentsAsync()
    {
        var ids = new List<Guid>();
        for (var i = 1; i <= scale.Departments; i++)
            ids.Add((await api.PostAsync("/Department", _seed, new { code = $"{Prefix}-K{i:00}", name = $"Khoa thử {i:00}", effectiveFrom = "2020-01-01" }))
                .EnsureOk("Department").Json.Id());
        foreach (var id in ids) (await api.PostAsync($"/Department/{id}/Submit", _seed)).EnsureOk("Department submit");
        await ApproveAllAsync(ids, async id => (await api.GetAsync($"/Department/{id}", _seed)).Body?["status"]?.GetValue<string>() == "Active");
        return ids;
    }

    private async Task<List<(Guid Id, string Code)>> EmployeesAsync(IReadOnlyList<Guid> departments)
    {
        var result = new (Guid, string)[scale.Employees];
        await Parallel.ForEachAsync(Enumerable.Range(0, scale.Employees), Options, async (i, _) =>
        {
            var code = $"{Prefix}{i + 1:0000}";
            var id = (await api.PostAsync("/Employee", _seed, new { code, name = $"Nhân viên thử {i + 1:0000}", hireDate = "2020-01-01" })).EnsureOk("Employee").Json.Id();
            result[i] = (id, code);
        });
        _ = departments;
        return result.ToList();
    }

    private async Task VirtualUsersAsync(IReadOnlyList<(Guid Id, string Code)> employees)
    {
        var staffRole = await RoleIdAsync($"{Prefix}_NV");
        var managerRole = await RoleIdAsync($"{Prefix}_TK");
        for (var i = 0; i < scale.Staff + scale.Managers; i++)
        {
            var manager = i >= scale.Staff;
            var login = manager ? $"lt_tk{i - scale.Staff + 1:00}" : $"lt_nv{i + 1:000}";
            await UserAsync(login, "Employee", employees[i].Id, manager ? managerRole : staffRole);
            (manager ? _state.ManagerLogins : _state.StaffLogins).Add(login);
            _state.EmployeeOfLogin[login] = employees[i].Id;
        }
    }

    // ---------- Chấm công ----------

    private async Task AttendanceAsync(IReadOnlyList<(Guid Id, string Code)> employees)
    {
        var shift = (await api.PostAsync("/Work_Shift", _seed, new { code = $"{Prefix}-HC", name = "Hành chính (thử tải)", startTime = "07:30:00", endTime = "16:30:00",
            crossesMidnight = false, breakMinutes = 60 })).EnsureOk("Work_Shift").Json.Id();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-scale.Months);
        for (var m = 0; m < scale.Months; m++)
        {
            var start = firstMonth.AddMonths(m);
            var end = start.AddMonths(1).AddDays(-1);
            foreach (var chunk in employees.Chunk(100))
                (await api.PostAsync("/Shift_Assignment", _seed, new { employeeIds = chunk.Select(e => e.Id), workShiftId = shift, fromDate = start, toDate = end }))
                    .EnsureOk("Shift_Assignment");

            var events = new List<object>();
            for (var d = start; d <= end; d = d.AddDays(1))
            {
                if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                foreach (var e in employees)
                {
                    if (_random.Next(100) < 4) continue; // ~4 % vắng
                    var inAt = new DateTimeOffset(d.ToDateTime(new TimeOnly(7, 15)), TimeSpan.FromHours(7)).AddMinutes(_random.Next(0, 30));
                    var outAt = new DateTimeOffset(d.ToDateTime(new TimeOnly(16, 30)), TimeSpan.FromHours(7)).AddMinutes(_random.Next(0, 40));
                    events.Add(new { employeeCode = e.Code, sourceEventId = $"{e.Code}-{d:yyyyMMdd}-I", occurredAt = inAt, payloadHash = (string?)null });
                    events.Add(new { employeeCode = e.Code, sourceEventId = $"{e.Code}-{d:yyyyMMdd}-O", occurredAt = outAt, payloadHash = (string?)null });
                }
            }
            await Parallel.ForEachAsync(events.Chunk(5000), new ParallelOptions { MaxDegreeOfParallelism = 2 }, async (batch, _) =>
                (await api.PostAsync("/Attendance_Raw/Import", _seed, new { source = $"{Prefix}-MAY", events = batch }, null)).EnsureOk("Attendance_Raw/Import"));
            var period = (await api.PostAsync("/Attendance_Period", _seed, new { code = $"{Prefix}-{start:yyyy-MM}", startDate = start, endDate = end })).EnsureOk("Period").Json.Id();
            (await api.PostAsync($"/Attendance_Period/{period}/Calculate", _seed, new { })).EnsureOk("Calculate");
            log.WriteLine($"    tháng {start:MM/yyyy}: {events.Count:N0} lượt chấm, đã tính công");
        }
        // Lịch ca tương lai: đơn nghỉ phải giao với ca đã phân (TIME_LEAVE_NO_SHIFT) – 2 tháng cho mọi người, 12 tháng cho người dùng ảo.
        var accounts = scale.Staff + scale.Managers;
        foreach (var chunk in employees.Chunk(100))
            (await api.PostAsync("/Shift_Assignment", _seed, new { employeeIds = chunk.Select(e => e.Id), workShiftId = shift, fromDate = today, toDate = today.AddDays(60) }))
                .EnsureOk("Shift_Assignment (tương lai)");
        (await api.PostAsync("/Shift_Assignment", _seed, new { employeeIds = employees.Take(accounts).Select(e => e.Id), workShiftId = shift,
            fromDate = today.AddDays(61), toDate = today.AddDays(400) })).EnsureOk("Shift_Assignment (người dùng ảo)");
    }

    private async Task GeofenceAsync() =>
        (await api.PostAsync("/Attendance_Geofence", _seed, new { code = $"{Prefix}-CS1", name = "Cơ sở chính (thử tải)", latitude = _state.GeofenceLatitude,
            longitude = _state.GeofenceLongitude, radiusMeters = 300, departmentId = (Guid?)null })).EnsureOk("Geofence");

    // ---------- Thiết bị ----------

    private async Task EquipmentAsync()
    {
        var type = (await api.PostAsync("/Equipment_Type", _seed, new { code = $"{Prefix}-MAY", name = "Máy thử tải" })).EnsureOk("Equipment_Type").Json.Id();
        var ids = new Guid[scale.Equipment];
        await Parallel.ForEachAsync(Enumerable.Range(0, scale.Equipment), Options, async (i, _) =>
            ids[i] = (await api.PostAsync("/Equipment", _seed, new { typeId = type, code = $"{Prefix}-TB{i + 1:0000}", name = $"Thiết bị thử {i + 1:0000}", model = "LT",
                serialNumber = $"LTSN{i + 1:000000}" })).EnsureOk("Equipment").Json.Id());

        var eligible = ids.Take(scale.EligibleEquipment).ToList();
        foreach (var id in eligible) (await api.PostAsync($"/Equipment/{id}/Submit", _seed)).EnsureOk("Equipment submit");
        await ApproveAllAsync(eligible, async id => (await api.GetAsync($"/Equipment/{id}", _seed)).Body?["lifecycleStatus"]?.GetValue<string>() is "Active" or "In_Use");

        (await api.PostAsync("/Equipment_Requirement", _seed, new { equipmentTypeId = type, kind = "Calibration", scope = "Toàn dải", isRequired = true, expiryRequired = true,
            effectiveFrom = "2020-01-01", basis = "Kiểm thử tải" })).EnsureOk("Requirement");
        var evidence = (await api.PostAsync("/Document", _seed, new { code = $"{Prefix}-GCN", name = "Giấy hiệu chuẩn (thử tải)", type = "Bang_Chung", classification = "Noi_Bo" }))
            .EnsureOk("Evidence doc").Json.Id();
        var version = (await api.PostFormAsync($"/Document/{evidence}/Versions", _seed, new Dictionary<string, string?>(), "giay-hieu-chuan.pdf", Pdf)).EnsureOk("Evidence version").Json.Id();

        var certs = new Guid[eligible.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, eligible.Count), Options, async (i, _) =>
        {
            var cert = (await api.PostAsync("/Equipment_Certificate", _seed, new { equipmentId = eligible[i], kind = "Calibration", number = $"{Prefix}-HC{i + 1:0000}",
                issuer = "Trung tâm đo lường", performedDate = "2026-01-01", issuedDate = "2026-01-02", timeBasis = "Date_Only", validFrom = "2026-01-01",
                validTo = "2028-12-31", noExpiry = false })).EnsureOk("Certificate").Json.Id();
            (await api.PostAsync($"/Equipment_Certificate/{cert}/Scopes", _seed, new { parameter = "Toàn dải", assessment = "Đạt" })).EnsureOk("Scope");
            (await api.PostAsync($"/Equipment_Certificate/{cert}/Documents", _seed, new { documentVersionId = version })).EnsureOk("Evidence link");
            var detail = (await api.GetAsync($"/Equipment_Certificate/{cert}", _seed)).EnsureOk("Certificate get");
            (await api.PostAsync($"/Equipment_Certificate/{cert}/Verify", _seed, new { verificationStatus = "Verified", acceptanceResult = "Accepted" }, detail.ETag))
                .EnsureOk("Verify");
            (await api.PostAsync($"/Equipment_Certificate/{cert}/Submit", _seed)).EnsureOk("Certificate submit");
            certs[i] = cert;
        });
        await ApproveAllAsync(certs, async id =>
            (await api.GetAsync($"/Equipment_Certificate/{id}", _seed)).Body?["certificate"]?["lifecycleStatus"]?.GetValue<string>() == "Active");
        _state.EligibleEquipmentIds = eligible;
    }

    // ---------- Văn bản ----------

    private async Task DocumentsAsync(IReadOnlyList<Guid> departments)
    {
        var types = new List<Guid>();
        foreach (var (code, name) in new[] { ("QD", "Quyết định"), ("CV", "Công văn"), ("QT", "Quy trình"), ("BM", "Biểu mẫu"), ("TB", "Thông báo") })
            types.Add((await api.PostAsync("/Document_Type", _seed, new { code = $"{Prefix}{code}", name = $"{name} (thử tải)", symbol = $"{Prefix}{code}", retentionYears = 10 }))
                .EnsureOk("Document_Type").Json.Id());
        var created = new Guid[scale.Documents];
        await Parallel.ForEachAsync(Enumerable.Range(0, scale.Documents), Options, async (i, _) =>
        {
            var fields = new Dictionary<string, string?>
            {
                ["name"] = $"Văn bản thử tải {i + 1:00000}", ["classification"] = "Noi_Bo", ["departmentId"] = departments[i % departments.Count].ToString(),
                ["documentTypeId"] = types[i % types.Count].ToString(), ["direction"] = "Internal", ["urgency"] = "Normal",
                ["documentDate"] = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-(i % 700)).ToString("yyyy-MM-dd"), ["summary"] = $"Trích yếu văn bản thử tải số {i + 1}",
            };
            created[i] = (await api.PostFormAsync("/Document_Registry", _seed, fields, $"van-ban-{i + 1:00000}.pdf", Pdf)).EnsureOk("Document_Registry").Json["document"]!.Id();
        });

        var publish = created.Take(scale.PublishedDocuments).ToList();
        foreach (var id in publish) (await api.PostAsync($"/Document/{id}/Submit", _seed)).EnsureOk("Document submit");
        await ApproveAllAsync(publish, async id => (await api.GetAsync($"/Document/{id}", _seed)).Body?["status"]?.GetValue<string>() == "Reviewed");
        var staffEmployees = _state.StaffLogins.Select(l => _state.EmployeeOfLogin[l]).ToList();
        foreach (var id in publish)
        {
            var doc = (await api.GetAsync($"/Document/{id}", _seed)).EnsureOk("Document get");
            (await api.PostAsync($"/Document/{id}/Publish", _seed, null, doc.ETag)).EnsureOk("Publish");
            (await api.PostAsync($"/Document/{id}/Read_Requirements", _seed, new { employeeIds = staffEmployees, departmentIds = (Guid[]?)null, dueDate = (DateOnly?)null }))
                .EnsureOk("Read requirement");
            var registry = (await api.GetAsync($"/Document_Registry/{id}", _seed)).EnsureOk("Registry entry");
            _state.PublishedVersionIds.Add(registry.Json["latestVersionId"]!.GetValue<Guid>());
        }
    }

    // ---------- Khách hàng, khiếu nại ----------

    private async Task CustomersAsync(IReadOnlyList<(Guid Id, string Code)> employees)
    {
        var customers = new Guid[scale.Customers];
        await Parallel.ForEachAsync(Enumerable.Range(0, scale.Customers), Options, async (i, _) =>
            customers[i] = (await api.PostAsync("/Customer", _seed, new
            {
                newPartner = new { code = $"{Prefix}-KH{i + 1:00000}", name = $"Khách hàng thử {i + 1:00000}", type = i % 3 == 0 ? "Organization" : "Individual" },
                ownerEmployeeId = employees[i % (scale.Staff + scale.Managers)].Id, segment = i % 2 == 0 ? "Thuong" : "Than_Thiet", confirmDuplicate = true,
            })).EnsureOk("Customer").Json["customer"]!.Id());
        // Hồ sơ khiếu nại chỉ gắn được khách hàng đã duyệt: duyệt 10 % khách hàng (tối thiểu 20), hồ sơ phân bổ vào nhóm này.
        var active = customers.Take(Math.Max(20, scale.Customers / 10)).ToList();
        foreach (var id in active) (await api.PostAsync($"/Customer/{id}/Submit", _seed)).EnsureOk("Customer submit");
        await ApproveAllAsync(active, async id => (await api.GetAsync($"/Customer/{id}", _seed)).Body?["customer"]?["status"]?.GetValue<string>() == "Active");
        await Parallel.ForEachAsync(Enumerable.Range(0, scale.Cases), Options, async (i, _) =>
            (await api.PostAsync("/Case", _seed, new { customerId = active[i % active.Count], type = i % 2 == 0 ? "Khieu_Nai" : "Phan_Anh", priority = "Thuong",
                content = $"Nội dung phản ánh thử tải số {i + 1}" })).EnsureOk("Case"));
    }

    // ---------- Đơn nghỉ chờ duyệt (việc trong hộp duyệt của trưởng khoa) ----------

    private async Task PendingLeavesAsync(IReadOnlyList<(Guid Id, string Code)> employees)
    {
        var start = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(7);
        await Parallel.ForEachAsync(Enumerable.Range(0, scale.PendingLeaves), Options, async (i, _) =>
        {
            var e = employees[(scale.Staff + scale.Managers + i) % employees.Count];
            var day = start.AddDays(i / employees.Count);
            var leave = (await api.PostAsync("/Leave_Request", _seed, new
            {
                employeeId = e.Id, type = "Unpaid", startAt = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)),
                endAt = new DateTimeOffset(day.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)), reason = "Đơn nghỉ thử tải",
            })).EnsureOk("Leave");
            (await api.PostAsync($"/Leave_Request/{leave.Json.Id()}/Submit", _seed)).EnsureOk("Leave submit");
        });
    }

    // ---------- Tiện ích ----------

    private ParallelOptions Options => new() { MaxDegreeOfParallelism = parallelism };

    private async Task Step(string name, Func<Task> action)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        log.WriteLine($"[{DateTime.Now:HH:mm:ss}] {name}…");
        await action();
        log.WriteLine($"    xong sau {watch.Elapsed:mm\\:ss}");
    }

    private async Task<T> Step<T>(string name, Func<Task<T>> action)
    {
        T result = default!;
        Func<Task> run = async () => { result = await action(); }; // khối lệnh: tránh chọn lại overload Step<T> (đệ quy vô hạn)
        await Step(name, run);
        return result;
    }
}
