using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Cases.Application;
using Ems.Modules.Cases.Application.Policies;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Cases.Application.Reports;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Cases;

/// <summary>
/// CASE FR-CASE-001..008, UAT-115..122, UAT-X-024, NV-09, BR-CASE-01, SQ10, AC07 qua pipeline thật và quy trình SYS thật.
/// Đồng hồ: thứ Ba 10/11/2026 10:00 giờ Việt Nam; lịch T2–T6 08:00–12:00, 13:00–17:00.
/// </summary>
public sealed class CaseTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _approver, _requester, _requesterEmployee, _owner, _ownerEmployee, _coordinator, _coordinatorEmployee;
    private SLAPolicyDto _normal = null!, _urgent = null!;

    private const string Calendar = """{"days":{"Monday":[["08:00","12:00"],["13:00","17:00"]],"Tuesday":[["08:00","12:00"],["13:00","17:00"]],"Wednesday":[["08:00","12:00"],["13:00","17:00"]],"Thursday":[["08:00","12:00"],["13:00","17:00"]],"Friday":[["08:00","12:00"],["13:00","17:00"]]},"holidays":["2026-11-20"]}""";

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private static DateTimeOffset Vn(int month, int day, int hour, int minute) => new(2026, month, day, hour, minute, 0, TimeSpan.FromHours(7));

    private async Task SeedAsync()
    {
        _author = _app.User.UserId;
        _requesterEmployee = (await _app.Send(new CreateEmployeeCommand("NV01", "Người gửi", null, null, null, null, null))).Value.Id;
        _requester = (await _app.Send(new CreateUserCommand("nv01", "Employee", _requesterEmployee, null))).Value.Id;
        _ownerEmployee = (await _app.Send(new CreateEmployeeCommand("XL01", "Người xử lý", null, null, null, null, null))).Value.Id; // CRM: chọn người phụ trách theo nhân viên
        _owner = (await _app.Send(new CreateUserCommand("xl01", "Employee", _ownerEmployee, null))).Value.Id;
        _coordinatorEmployee = (await _app.Send(new CreateEmployeeCommand("PH01", "Người phối hợp", null, null, null, null, null))).Value.Id;
        _coordinator = (await _app.Send(new CreateUserCommand("ph01", "Employee", _coordinatorEmployee, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-case", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand("QT-CASE", "Duyệt kết quả", "Case")))
            .Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
        var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
            _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
        _normal = await PolicyAsync("SLA-THUONG", 60, 480, """["Waiting_Info"]""");
        _urgent = await PolicyAsync("SLA-KHAN", 30, 240, "[]");
    }

    private async Task<SLAPolicyDto> PolicyAsync(string code, int response, int resolution, string pauses)
    {
        var created = await _app.Send(new CreateSlaPolicyCommand(code, response, resolution, Calendar, pauses));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        await _app.ApproveAsync("SLA_Policy", created.Value.Policy.Id);
        return created.Value.Policy;
    }

    /// <summary>Hồ sơ nội bộ do nhân viên tự gửi (đã tiếp nhận).</summary>
    private async Task<CaseDetailDto> InternalAsync(string priority = "Thuong", string classification = "Normal")
    {
        var me = _app.User.UserId;
        _app.User.UserId = _requester;
        var draft = (await _app.Send(new CreateCaseCommand(null, "Khieu_Nai", priority, classification, "Máy chấm công hỏng ở tầng 2"))).Value;
        var received = await _app.Send(new ReceiveCaseCommand(draft.Case.Id, V(draft.RowVersion)));
        Assert.True(received.IsSuccess, received.IsFailure ? received.Error.Code : null);
        _app.User.UserId = me;
        return await GetAsync(draft.Case.Id);
    }

    private async Task<CaseDetailDto> GetAsync(Guid id) => (await _app.Send(new GetCaseQuery(id))).Value;

    private async Task<CaseDetailDto> AssignAsync(Guid id, Guid owner, string? reason = null) =>
        (await _app.Send(new AssignCaseCommand(id, V((await GetAsync(id)).RowVersion), EmployeeOf(owner), reason))).Value;

    /// <summary>Chủ trì/người phối hợp chọn theo nhân viên (chốt 2026-11-13).</summary>
    private Guid EmployeeOf(Guid user) => user == _owner ? _ownerEmployee : user == _coordinator ? _coordinatorEmployee : user;

    private async Task Decide(Guid instanceId, WorkflowTaskDecision decision)
    {
        var me = _app.User.UserId;
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instanceId && t.Status == WorkflowTaskStatus.Pending));
        _app.User.UserId = _approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id, decision,
            decision == WorkflowTaskDecision.Approved ? null : "Bổ sung"))).IsSuccess);
        _app.User.UserId = me;
        await _app.RunWorkflowOutboxAsync();
    }

    private async Task<CaseDetailDto> ResolvedAsync(Guid id)
    {
        var instance = (await _app.Send(new SubmitCaseResolutionCommand(id, V((await GetAsync(id)).RowVersion), "Đã thay máy chấm công"))).Value;
        await Decide(instance.Id, WorkflowTaskDecision.Approved);
        return await GetAsync(id);
    }

    // ---- UAT-X-024, NV-09: lịch làm việc, cuối tuần, tạm dừng ----

    [Fact]
    public void UAT_X_024_working_minutes_skip_weekend_lunch_holiday_and_pauses()
    {
        var calendar = SlaCalendar.Parse(Calendar).Value;
        Assert.Equal(60, calendar.WorkingMinutes(Vn(11, 13, 16, 30), Vn(11, 16, 8, 30))); // thứ Sáu 16:30 → thứ Hai 08:30
        Assert.Equal(Vn(11, 16, 8, 30), calendar.AddWorkingMinutes(Vn(11, 13, 16, 30), 60));
        Assert.Equal(60, calendar.WorkingMinutes(Vn(11, 16, 11, 30), Vn(11, 16, 13, 30))); // nghỉ trưa không tính
        Assert.Equal(Vn(11, 23, 9, 0), calendar.AddWorkingMinutes(Vn(11, 19, 17, 0), 60)); // 20/11 nghỉ lễ, 21–22 cuối tuần
        Assert.True(SlaCalendar.Parse("""{"days":{"Monday":[["12:00","08:00"]]}}""").IsFailure);
        Assert.True(SlaCalendar.Parse("""{"days":{"Funday":[["08:00","12:00"]]}}""").IsFailure);
        Assert.True(SlaPauseStates.Parse("""["Ngu"]""").IsFailure);

        var company = Guid.NewGuid();
        var policy = SLAPolicy.Create(company, "P", 1, 60, 480, Calendar, """["Waiting_Info"]""");
        var policyId = Guid.NewGuid(); // chưa lưu qua EF: dùng mã riêng
        var caseId = Guid.NewGuid();
        var events = new List<SLAEvent>
        {
            SLAEvent.Create(company, caseId, policyId, SLAEventType.Started, Vn(11, 13, 16, 30), null),
            SLAEvent.Create(company, caseId, policyId, SLAEventType.Paused, Vn(11, 13, 16, 45), "Chờ ảnh chụp"),
            SLAEvent.Create(company, caseId, policyId, SLAEventType.Resumed, Vn(11, 16, 9, 0), "Đã bổ sung"),
            SLAEvent.Create(company, caseId, policyId, SLAEventType.Responded, Vn(11, 16, 9, 10), null),
            SLAEvent.Create(company, caseId, policyId, SLAEventType.Resolved, Vn(11, 16, 10, 0), null),
        };
        var figures = SlaClock.Compute(events, new Dictionary<Guid, SLAPolicy> { [policyId] = policy }, Vn(11, 17, 8, 0))!;
        Assert.Equal((75, 75, 25), (figures.ElapsedMinutes, figures.PausedMinutes, figures.ResponseMinutes!.Value)); // 15 + 60 chạy; 15 + 60 dừng
        Assert.Equal(75, figures.ResolutionMinutes);
        Assert.False(figures.ResponseBreached || figures.ResolutionBreached);
        Assert.Equal(ErrorType.Validation, Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() =>
            SLAEvent.Create(company, caseId, policyId, SLAEventType.Paused, Vn(11, 13, 16, 45), " ")).Error.Type);
    }

    // ---- FR-CASE-001/005 tiếp nhận, công khai – nội bộ (UAT-115, UAT-119) ----

    [Fact]
    public async Task UAT115_UAT119_internal_requester_sees_only_public_part_and_external_needs_receive_permission()
    {
        await SeedAsync();
        var item = await InternalAsync();
        Assert.Equal(("Received", _normal.Id), (item.Case.Status, item.Case.SLAPolicyId));
        Assert.Matches(@"^HS-20261110-\d{4}$", item.Case.Number);
        Assert.Equal("Started", Assert.Single(item.Sla!.Events).Type);
        await AssignAsync(item.Case.Id, _owner);

        _app.Clock.Now = _app.Clock.Now.AddMinutes(20);
        await _app.Send(new AddCaseActivityCommand(item.Case.Id, "Note", "Nghi do nguồn điện"));
        await _app.Send(new AddCaseActivityCommand(item.Case.Id, "Message", "Đã ghi nhận, kỹ thuật sẽ kiểm tra"));
        var staff = await GetAsync(item.Case.Id);
        Assert.Contains(staff.Activities, a => a.Type == "Note");
        Assert.Equal(20, staff.Sla!.ResponseMinutes); // lần trả lời công khai đầu tiên

        _app.User.UserId = _requester;
        var own = await GetAsync(item.Case.Id);
        Assert.True(own.RequesterView);
        Assert.DoesNotContain(own.Activities, a => a.Visibility == "Internal"); // SQ10: ghi chú nội bộ không phát cho người gửi
        Assert.Empty(own.Participants);
        _app.User.UserId = _author;

        _app.Permissions.Denied.Add(CasePermissions.ActivityReadInternal);
        Assert.DoesNotContain((await GetAsync(item.Case.Id)).Activities, a => a.Type == "Note");
        _app.Permissions.Denied.Clear();

        // Bên ngoài: cần quyền ghi nhận và khách hàng đang hoạt động.
        var customer = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest("KH01", "Công ty A", "Organization", null, null), _ownerEmployee, null,
            false))).Value;
        Assert.Equal("CASE_CUSTOMER_NOT_ACTIVE", (await _app.Send(new CreateCaseCommand(customer.Customer.Id, "Phan_Anh", "Thuong", null, "Giao hàng chậm")))
            .Error.Code);
        await _app.ApproveAsync("Customer", customer.Customer.Id);
        _app.Permissions.Denied.Add(CasePermissions.CaseReceive);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new CreateCaseCommand(customer.Customer.Id, "Phan_Anh", "Thuong", null, "Giao hàng chậm")))
            .Error.Type);
        _app.Permissions.Denied.Clear();
        var external = (await _app.Send(new CreateCaseCommand(customer.Customer.Id, "Phan_Anh", "Thuong", null, "Giao hàng chậm"))).Value;
        Assert.Equal((customer.Customer.Id, (Guid?)null), (external.Case.CustomerId, external.Case.EmployeeId));
        // Tên khách hàng trả kèm (người xử lý không cần quyền đọc CRM – 2026-11-13).
        Assert.Equal("Công ty A", external.CustomerName);
        Assert.Equal("Công ty A", (await _app.Send(new ListCasesQuery(new PageRequest(), null, null, null, false))).Value.Items
            .Single(c => c.Case.Id == external.Case.Id).CustomerName);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCaseCommand(null, "Khac", "Thuong", null, "x"))).Error.Type); // ngoài danh mục
    }

    // ---- FR-CASE-002 hồ sơ hạn chế (UAT-116) ----

    [Fact]
    public async Task UAT116_restricted_case_is_hidden_from_department_scope_but_visible_to_participants()
    {
        await SeedAsync();
        var restricted = await InternalAsync(classification: "Restricted");
        var normal = await InternalAsync();
        await AssignAsync(restricted.Case.Id, _owner);
        await AssignAsync(normal.Case.Id, _owner);

        _app.User.UserId = _coordinator;
        _app.Permissions.Denied.Add(CasePermissions.CaseReadRestricted);
        var visible = (await _app.Send(new ListCasesQuery(new PageRequest(), null, null, null, false))).Value.Items.Select(c => c.Case.Id).ToList();
        Assert.Contains(normal.Case.Id, visible);
        Assert.DoesNotContain(restricted.Case.Id, visible); // phạm vi toàn công ty vẫn không thấy hồ sơ hạn chế
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetCaseQuery(restricted.Case.Id))).Error.Type);

        _app.User.UserId = _owner; // chủ trì (người tham gia) thêm người phối hợp
        Assert.True((await _app.Send(new AddCaseParticipantCommand(restricted.Case.Id, _coordinatorEmployee))).IsSuccess);
        _app.User.UserId = _coordinator;
        Assert.True((await _app.Send(new GetCaseQuery(restricted.Case.Id))).IsSuccess); // người phối hợp
        _app.User.UserId = _owner;
        Assert.True((await _app.Send(new GetCaseQuery(restricted.Case.Id))).IsSuccess); // chủ trì
    }

    // ---- FR-CASE-003 phân công (UAT-117) ----

    [Fact]
    public async Task UAT117_owner_change_needs_reason_and_requester_cannot_decide_own_case()
    {
        await SeedAsync();
        var item = await InternalAsync();
        var assigned = await AssignAsync(item.Case.Id, _owner);
        Assert.Equal(("In_Progress", _owner), (assigned.Case.Status, assigned.Case.OwnerUserId!.Value));
        Assert.True((await _app.Send(new AssignCaseCommand(item.Case.Id, V(assigned.RowVersion), _coordinatorEmployee, null))).Error.FieldErrors!.ContainsKey("reason"));
        var changed = (await _app.Send(new AssignCaseCommand(item.Case.Id, V(assigned.RowVersion), _coordinatorEmployee, "Chuyển kỹ thuật điện"))).Value;
        Assert.Contains(changed.Activities, a => a.Type == "Assignment" && a.Content.Contains("Chuyển kỹ thuật điện"));
        // Chọn theo nhân viên (chốt 2026-11-13): nhật ký và bản đọc dùng "mã – tên"; nhân viên chưa có tài khoản → lỗi trường.
        Assert.Contains(changed.Activities, a => a.Content.Contains("XL01 – Người xử lý → PH01 – Người phối hợp"));
        Assert.Equal(("PH01 – Người phối hợp", _coordinatorEmployee), (changed.People[_coordinator], changed.OwnerEmployeeId));
        var noAccount = (await _app.Send(new CreateEmployeeCommand("NA01", "Chưa có tài khoản", null, null, null, null, null))).Value.Id;
        Assert.Equal("ownerEmployeeId", (await _app.Send(new AssignCaseCommand(item.Case.Id, V(changed.RowVersion), noAccount, "x"))).Error.FieldErrors!
            .Keys.Single());

        _app.User.UserId = _requester; // người gửi (dù có quyền) không tự thay kết luận
        Assert.Equal("CASE_REQUESTER_CANNOT_DECIDE", (await _app.Send(new SubmitCaseResolutionCommand(item.Case.Id, V(changed.RowVersion), "Tự xử lý xong"))).Error.Code);
    }

    // ---- FR-CASE-004 SLA, ưu tiên, tạm dừng (UAT-118) ----

    [Fact]
    public async Task UAT118_pause_only_with_allowed_state_and_reason_priority_change_keeps_history()
    {
        await SeedAsync();
        var item = await InternalAsync();
        var id = item.Case.Id;
        await AssignAsync(id, _owner);

        _app.Clock.Now = _app.Clock.Now.AddMinutes(30);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new RequestCaseInfoCommand(id, V((await GetAsync(id)).RowVersion), " "))).Error.Type);
        var waiting = (await _app.Send(new RequestCaseInfoCommand(id, V((await GetAsync(id)).RowVersion), "Gửi ảnh chụp lỗi"))).Value;
        Assert.Equal("Waiting_Info", waiting.Case.Status);
        Assert.True(waiting.Sla!.Paused);
        Assert.Equal("Gửi ảnh chụp lỗi", waiting.Sla.Events.Single(e => e.Type == "Paused").Reason);

        _app.Clock.Now = _app.Clock.Now.AddMinutes(60); // chờ người gửi: không tính vào SLA
        _app.User.UserId = _requester;
        var supplemented = (await _app.Send(new SupplementCaseCommand(id, V(waiting.RowVersion), "Ảnh đính kèm"))).Value;
        _app.User.UserId = _author;
        Assert.Equal("In_Progress", supplemented.Case.Status);
        var resumed = await GetAsync(id);
        Assert.Equal((30, 60), (resumed.Sla!.ElapsedMinutes, resumed.Sla.PausedMinutes));

        // Đổi ưu tiên: ghi lịch sử, áp chính sách mới từ thời điểm đổi; sự kiện cũ giữ nguyên chính sách cũ (BR-CASE-01).
        Assert.True((await _app.Send(new ClassifyCaseCommand(id, V(resumed.RowVersion), "Khieu_Nai", "Khan", "Normal", null))).Error.FieldErrors!
            .ContainsKey("reason"));
        var urgent = (await _app.Send(new ClassifyCaseCommand(id, V(resumed.RowVersion), "Khieu_Nai", "Khan", "Normal", "Ảnh hưởng cả khoa"))).Value;
        Assert.Equal(_urgent.Id, urgent.Case.SLAPolicyId);
        Assert.Equal((30, 240), (urgent.Sla!.ResponseTargetMinutes, urgent.Sla.ResolutionTargetMinutes));
        Assert.Contains(urgent.Sla.Events, e => e.Type == "Priority_Changed" && e.Reason!.Contains("Thuong → Khan"));
        Assert.Equal(_normal.Id, urgent.Sla.Events.First(e => e.Type == "Started").SLAPolicyId);

        // Chính sách khẩn không cho dừng: chờ bổ sung không dừng SLA.
        var again = (await _app.Send(new RequestCaseInfoCommand(id, V(urgent.RowVersion), "Xác nhận vị trí"))).Value;
        Assert.Equal("Waiting_Info", again.Case.Status);
        Assert.False(again.Sla!.Paused);
        Assert.Single(again.Sla.Events, e => e.Type == "Paused");
    }

    // ---- FR-CASE-006 duyệt, đóng, mở lại (UAT-120) ----

    [Fact]
    public async Task UAT120_result_is_approved_then_closed_and_reopen_keeps_the_same_case_history()
    {
        await SeedAsync();
        var item = await InternalAsync();
        var id = item.Case.Id;
        await AssignAsync(id, _owner);
        Assert.Equal("CASE_NOT_RESOLVED", (await _app.Send(new CloseCaseCommand(id, V((await GetAsync(id)).RowVersion), "Xong"))).Error.Code);

        var first = (await _app.Send(new SubmitCaseResolutionCommand(id, V((await GetAsync(id)).RowVersion), "Đã kiểm tra"))).Value;
        Assert.Equal("Pending_Approval", (await GetAsync(id)).Case.Status);
        await Decide(first.Id, WorkflowTaskDecision.Returned);
        Assert.Equal("In_Progress", (await GetAsync(id)).Case.Status);

        _app.Clock.Now = _app.Clock.Now.AddMinutes(90);
        var resolved = await ResolvedAsync(id);
        Assert.Equal("Resolved", resolved.Case.Status);
        Assert.Equal(90, resolved.Sla!.ResolutionMinutes);

        var closed = (await _app.Send(new CloseCaseCommand(id, V(resolved.RowVersion), "Máy đã được thay, cảm ơn anh/chị"))).Value;
        Assert.Equal("Closed", closed.Detail.Case.Status);
        Assert.Null(closed.ResponseEmailCampaignId); // nội bộ: thông báo, không email
        Assert.True(await _app.Eml(db => db.Notifications.AnyAsync(n => n.UserId == _requester && n.SourceId == id)));

        var reopened = (await _app.Send(new ReopenCaseCommand(id, V(closed.RowVersion), "Máy lại hỏng sau 1 ngày"))).Value;
        Assert.Equal((id, "In_Progress"), (reopened.Case.Id, reopened.Case.Status));
        Assert.Contains(reopened.Activities, a => a.Type == "Response"); // lịch sử cũ còn nguyên
        Assert.Contains(reopened.Activities, a => a.Type == "Reopen" && a.Content.Contains("hỏng sau 1 ngày"));
        Assert.True(reopened.Sla!.Running);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new ReopenCaseCommand(id, V(reopened.RowVersion), " "))).Error.Type);
    }

    // ---- FR-CASE-007 liên thông (UAT-121) ----

    [Fact]
    public async Task UAT121_one_source_request_is_the_origin_of_only_one_open_case()
    {
        await SeedAsync();
        var customer = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest("KH09", "Công ty B", "Organization", null, null), _ownerEmployee, null,
            false))).Value;
        var a = await InternalAsync();
        var b = await InternalAsync();
        Assert.True((await _app.Send(new AddCaseLinkCommand(a.Case.Id, "Customer", customer.Customer.Id, "Origin"))).IsSuccess);
        Assert.Equal("CASE_LINK_EXISTS", (await _app.Send(new AddCaseLinkCommand(a.Case.Id, "Customer", customer.Customer.Id, "Related"))).Error.Code);
        var duplicate = await _app.Send(new AddCaseLinkCommand(b.Case.Id, "Customer", customer.Customer.Id, "Origin"));
        Assert.Equal("CASE_SOURCE_ALREADY_OPEN", duplicate.Error.Code);
        Assert.Contains(a.Case.Number, duplicate.Error.Message);
        Assert.True((await _app.Send(new AddCaseLinkCommand(b.Case.Id, "Customer", customer.Customer.Id, "Related"))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AddCaseLinkCommand(b.Case.Id, "Khong_Co", Guid.NewGuid(), "Related"))).Error.Type);
        Assert.Equal("CUSTOMER_REFERENCE_NOT_FOUND", (await _app.Send(new AddCaseLinkCommand(b.Case.Id, "Customer", Guid.NewGuid(), "Related"))).Error.Code);

        // Hồ sơ A đóng → nguồn được làm nguồn phát sinh của hồ sơ khác.
        var c = await InternalAsync();
        await AssignAsync(a.Case.Id, _owner);
        var resolved = await ResolvedAsync(a.Case.Id);
        Assert.True((await _app.Send(new CloseCaseCommand(a.Case.Id, V(resolved.RowVersion), "Đã xử lý"))).IsSuccess);
        Assert.True((await _app.Send(new AddCaseLinkCommand(c.Case.Id, "Customer", customer.Customer.Id, "Origin"))).IsSuccess);
    }

    // ---- FR-CASE-008 báo cáo, đánh giá (UAT-122) ----

    [Fact]
    public async Task UAT122_report_separates_waiting_for_requester_from_unit_overdue_with_cause_and_satisfaction()
    {
        await SeedAsync();
        var waiting = await InternalAsync();
        await AssignAsync(waiting.Case.Id, _owner);
        await _app.Send(new RequestCaseInfoCommand(waiting.Case.Id, V((await GetAsync(waiting.Case.Id)).RowVersion), "Thiếu thông tin"));
        var late = await InternalAsync();
        await AssignAsync(late.Case.Id, _owner);

        _app.Clock.Now = _app.Clock.Now.AddDays(2); // thứ Năm 10:00: 2 ngày làm việc trôi qua (> 480 phút)
        var resolved = await ResolvedAsync(late.Case.Id);
        var closed = (await _app.Send(new CloseCaseCommand(late.Case.Id, V(resolved.RowVersion), "Đã xử lý"))).Value;

        Assert.True((await _app.Send(new RecordCaseFeedbackCommand(late.Case.Id, "Khac", null, null))).Error.FieldErrors!.ContainsKey("causeCategory"));
        _app.User.UserId = _requester;
        Assert.Equal("CASE_REQUESTER_CANNOT_DECIDE", (await _app.Send(new RecordCaseFeedbackCommand(late.Case.Id, "Thiet_Bi", 2, null))).Error.Code);
        Assert.True((await _app.Send(new RecordCaseFeedbackCommand(late.Case.Id, null, 2, "Xử lý chậm"))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new RecordCaseFeedbackCommand(late.Case.Id, null, 6, null))).Error.Type);
        _app.User.UserId = _author;
        await _app.Send(new RecordCaseFeedbackCommand(late.Case.Id, "Thiet_Bi", null, null));
        Assert.NotNull(closed);

        var report = (await _app.Send(new GetCaseReportQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null))).Value;
        Assert.Equal((2, 1), (report.Received, report.Closed));
        Assert.Equal(1, report.ResolutionBreachedByUnit); // hồ sơ chạy SLA quá 480 phút
        Assert.Equal(1, report.CasesWithWaiting);
        Assert.True(report.WaitingForRequesterMinutes >= 960); // hồ sơ chờ bổ sung không tính quá hạn
        Assert.Equal(1, report.ByCause.Single(c => c.Key == "Thiet_Bi").Count);
        Assert.Contains("chờ người gửi", report.Basis);
    }

    // ---- NV-09, BR-CASE-01 chính sách SLA có phiên bản ----

    [Fact]
    public async Task NV09_policy_versions_are_approved_and_cases_keep_their_assigned_version()
    {
        await SeedAsync();
        var item = await InternalAsync();
        var views = (await _app.Send(new ListSlaPoliciesQuery("SLA-THUONG"))).Value;
        var v1 = Assert.Single(views);
        Assert.Equal("Active", v1.Status);
        Assert.Equal("CASE_POLICY_NOT_DRAFT", (await _app.Send(new UpdateSlaPolicyCommand(v1.Policy.Id, V(v1.RowVersion), 30, 480, Calendar, "[]"))).Error.Code);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateSlaPolicyCommand("SLA-THUONG", 30, 480, "{}", "[]"))).Error.Type);

        var v2 = (await _app.Send(new CreateSlaPolicyCommand("SLA-THUONG", 30, 240, Calendar, """["Waiting_Info"]"""))).Value;
        Assert.Equal((2, "Draft"), (v2.Policy.VersionNumber, v2.Status));
        Assert.Equal("CASE_POLICY_PENDING_EXISTS", (await _app.Send(new CreateSlaPolicyCommand("SLA-THUONG", 30, 240, Calendar, "[]"))).Error.Code);
        await _app.ApproveAsync("SLA_Policy", v2.Policy.Id);
        var after = (await _app.Send(new ListSlaPoliciesQuery("SLA-THUONG"))).Value;
        Assert.Equal(["Retired", "Active"], after.Select(p => p.Status));
        Assert.Equal(_normal.Id, (await GetAsync(item.Case.Id)).Case.SLAPolicyId); // hồ sơ đã gán giữ phiên bản cũ
        Assert.Equal(v2.Policy.Id, (await InternalAsync()).Case.SLAPolicyId); // hồ sơ mới dùng bản mới
    }

    // ---- Rà soát luồng 2026-12-11: B4, B6, B13, C14 ----

    private Task<int> RunSlaAlerts() => _app.WithScope(sp => sp.GetRequiredService<ICaseSlaAlerts>().RunAsync(CancellationToken.None));

    private Task<List<string>> SlaTitles(Guid user, Guid caseId) =>
        _app.Eml(db => db.Notifications.Where(n => n.UserId == user && n.SourceId == caseId && n.Title.Contains("SLA")).Select(n => n.Title).ToListAsync());

    [Fact]
    public async Task B6_submit_result_with_stale_row_version_returns_412_and_starts_no_workflow()
    {
        await SeedAsync();
        var item = await InternalAsync();
        byte[] stale = [9, 9];
        await AssignAsync(item.Case.Id, _owner);

        var result = await _app.Send(new SubmitCaseResolutionCommand(item.Case.Id, stale, "Đã xử lý"));
        Assert.Equal((ErrorType.PreconditionFailed, "VERSION_MISMATCH"), (result.Error.Type, result.Error.Code));
        Assert.Equal("In_Progress", (await GetAsync(item.Case.Id)).Case.Status);
        Assert.False(await _app.Sys(db => db.WorkflowInstances.AnyAsync(w => w.ResourceId == item.Case.Id)));
    }

    [Fact]
    public async Task B13_case_without_sla_policy_is_processed_and_closed_without_sla_or_alerts()
    {
        await SeedAsync();
        var settings = await _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CaseOptions>>().Value));
        settings.Priorities.Add(new CasePriorityOption { Code = "Thap" }); // mức ưu tiên chưa gắn chính sách SLA
        var item = await InternalAsync("Thap");
        Assert.Null(item.Case.SLAPolicyId);
        Assert.Null(item.Sla);
        await AssignAsync(item.Case.Id, _owner);

        _app.Clock.Now = _app.Clock.Now.AddDays(10);
        Assert.Equal(0, await RunSlaAlerts());
        var resolved = await ResolvedAsync(item.Case.Id);
        Assert.Equal("Resolved", resolved.Case.Status);
        Assert.Null(resolved.Sla);
        Assert.True((await _app.Send(new CloseCaseCommand(item.Case.Id, V(resolved.RowVersion), "Đã xử lý"))).IsSuccess);
    }

    [Fact]
    public async Task C14_sla_job_warns_owner_escalates_on_breach_once_per_stage_and_skips_paused_cases()
    {
        await SeedAsync();
        var role = (await _app.Send(new Ems.Modules.Security.Application.Roles.CreateRoleCommand("SLA_LEAD", "Trực SLA"))).Value;
        Assert.True((await _app.Send(new AssignUserRoleCommand(_coordinator, role.Id, "Company", null, null, null))).IsSuccess);
        var settings = await _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CaseOptions>>().Value));
        settings.SlaAlerts.EscalationRoleCode = "SLA_LEAD";

        var item = await InternalAsync(); // SLA-THUONG: phản hồi 60, xử lý 480 phút làm việc
        await AssignAsync(item.Case.Id, _owner);
        var paused = await InternalAsync();
        var waiting = await AssignAsync(paused.Case.Id, _owner);
        Assert.True((await _app.Send(new RequestCaseInfoCommand(paused.Case.Id, V(waiting.RowVersion), "Gửi ảnh máy"))).IsSuccess); // NV-09: tạm dừng

        // Sắp quá hạn (≥ 80% hạn phản hồi): chỉ báo chủ trì.
        _app.Clock.Now = _app.Clock.Now.AddMinutes(50);
        Assert.True(await RunSlaAlerts() > 0);
        Assert.Contains(await SlaTitles(_owner, item.Case.Id), t => t.Contains("sắp quá hạn phản hồi"));
        Assert.Empty(await SlaTitles(_coordinator, item.Case.Id));
        Assert.Empty(await SlaTitles(_owner, paused.Case.Id)); // đang tạm dừng: không nhắc
        Assert.Equal(0, await RunSlaAlerts()); // chạy lại (hoặc Worker thứ hai) không tạo thêm

        // Đã quá hạn: leo thang tới chủ trì + vai trò cấu hình, một lần cho mỗi mức.
        _app.Clock.Now = _app.Clock.Now.AddMinutes(20);
        Assert.True(await RunSlaAlerts() > 0);
        Assert.Contains(await SlaTitles(_owner, item.Case.Id), t => t.Contains("đã quá hạn phản hồi"));
        Assert.Contains(await SlaTitles(_coordinator, item.Case.Id), t => t.Contains("đã quá hạn phản hồi"));
        Assert.Equal(0, await RunSlaAlerts());
        Assert.Empty(await SlaTitles(_owner, paused.Case.Id));

        // Tắt cảnh báo trên màn hình Cấu hình → không chạy.
        settings.SlaAlerts.Enabled = false;
        _app.Clock.Now = _app.Clock.Now.AddDays(5);
        Assert.Equal(0, await RunSlaAlerts());
    }

    [Fact]
    public async Task B4_closing_a_customer_case_queues_the_care_trigger_in_the_outbox_of_the_same_save()
    {
        await SeedAsync();
        var customer = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest("KH21", "Công ty C", "Organization", null, null), _ownerEmployee, null,
            false))).Value;
        await _app.ApproveAsync("Customer", customer.Customer.Id);
        var draft = (await _app.Send(new CreateCaseCommand(customer.Customer.Id, "Phan_Anh", "Thuong", null, "Giao hàng chậm"))).Value;
        var id = draft.Case.Id;
        Assert.True((await _app.Send(new ReceiveCaseCommand(id, V(draft.RowVersion)))).IsSuccess);
        await AssignAsync(id, _owner);
        var resolved = await ResolvedAsync(id);
        var marker = id.ToString();
        Assert.False(await _app.Sys(db => db.OutboxEvents.AnyAsync(e => e.Payload.Contains("\"CaseClosedForCustomer\"") && e.Payload.Contains(marker))));

        Assert.True((await _app.Send(new CloseCaseCommand(id, V(resolved.RowVersion), "Đã giao bổ sung"))).IsSuccess);
        var queued = await _app.Sys(db => db.OutboxEvents.Where(e => e.Payload.Contains("\"CaseClosedForCustomer\"") && e.Payload.Contains(marker))
            .ToListAsync());
        var row = Assert.Single(queued);
        Assert.Equal("Pending", row.State);

        // Worker: gọi CRM ngoài giao dịch đóng; CRM chống trùng theo hồ sơ nên chạy lại vẫn an toàn.
        var message = new Ems.BuildingBlocks.Infrastructure.Outbox.ClaimedOutboxEvent(row.Id, row.CompanyId, row.SourceType, row.SourceId, row.Payload, row.CreatedAt,
            row.CreatedByUserId);
        for (var i = 0; i < 2; i++)
            Assert.Equal(Ems.BuildingBlocks.Infrastructure.Outbox.OutboxHandleResult.Done, await _app.WithScope(sp =>
                new Ems.Modules.Cases.Infrastructure.CaseClosedForCustomerHandler(sp.GetRequiredService<ICustomerModuleApi>())
                    .HandleAsync(message, CancellationToken.None)));
    }

    public void Dispose() => _app.Dispose();
}
