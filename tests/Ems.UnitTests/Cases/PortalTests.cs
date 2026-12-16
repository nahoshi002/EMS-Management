using System.Text;
using Ems.Modules.Cases.Application;
using Ems.Modules.Cases.Application.Policies;
using Ems.Modules.Cases.Application.Portal;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Customers.Application.Portal;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Cases;

/// <summary>
/// Cổng EXT (chốt 2026-11-14; sổ 06 Phan_quyen EXT: CRM/CASE/DOC "Xem; gửi bổ sung khi được phép" – hồ sơ của chính đối tác; FR-CASE-001 UAT-115
/// "hồ sơ bên ngoài có biểu mẫu và quyền truy cập riêng"; FR-CASE-005 UAT-119 công khai – nội bộ).
/// </summary>
public sealed class PortalTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _staff, _portalUser, _ownerEmployee, _ownerUser, _customerId, _contactId;

    private const string Calendar = """{"days":{"Monday":[["00:00","23:59"]],"Tuesday":[["00:00","23:59"]],"Wednesday":[["00:00","23:59"]],"Thursday":[["00:00","23:59"]],"Friday":[["00:00","23:59"]],"Saturday":[["00:00","23:59"]],"Sunday":[["00:00","23:59"]]}}""";

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private static MemoryStream Pdf(string text) => new(Encoding.UTF8.GetBytes("%PDF- " + text));

    private async Task SeedAsync()
    {
        _staff = _app.User.UserId;
        _ownerEmployee = (await _app.Send(new CreateEmployeeCommand("XL01", "Người xử lý", null, null, null, null, null))).Value.Id;
        _ownerUser = (await _app.Send(new CreateUserCommand("xl01", "Employee", _ownerEmployee, null))).Value.Id;
        var policy = await _app.Send(new CreateSlaPolicyCommand("SLA-THUONG", 60, 480, Calendar, """["Waiting_Info"]"""));
        await _app.ApproveAsync("SLA_Policy", policy.Value.Policy.Id);

        var customer = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest("KH01", "Công ty A", "Organization", null, null), _ownerEmployee,
            null, false))).Value;
        await _app.ApproveAsync("Customer", customer.Customer.Id);
        _customerId = customer.Customer.Id;
        _contactId = (await _app.Send(new CreateContactCommand(_customerId, "Trần Liên Hệ", "lienhe@a.example", null, false))).Value.Id;
        _portalUser = (await _app.Send(new CreateUserCommand("kh01", "Partner", null, null))).Value.Id;
    }

    private async Task<T> AsPortal<T>(Func<Task<T>> action)
    {
        _app.User.UserId = _portalUser;
        try { return await action(); }
        finally { _app.User.UserId = _staff; }
    }

    [Fact]
    public async Task Portal_account_links_a_partner_user_to_one_contact_and_can_be_revoked()
    {
        await SeedAsync();
        var employeeUser = (await _app.Send(new CreateUserCommand("nv09", "Employee", null, null))).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new GrantPortalAccountCommand(_contactId, "nv09"))).Error.Type); // chỉ tài khoản Partner
        Assert.Equal(ErrorType.Validation, (await _app.Send(new GrantPortalAccountCommand(_contactId, "khong-co"))).Error.Type);

        var granted = await _app.Send(new GrantPortalAccountCommand(_contactId, "kh01"));
        Assert.True(granted.IsSuccess, granted.IsFailure ? granted.Error.Code : null);
        Assert.Equal(("kh01", "Trần Liên Hệ", true), (granted.Value.LoginName, granted.Value.ContactName, granted.Value.UserActive));
        Assert.Equal("CRM_PORTAL_USER_LINKED", (await _app.Send(new GrantPortalAccountCommand(_contactId, "kh01"))).Error.Code);
        await _app.Send(new CreateUserCommand("kh02", "Partner", null, null));
        Assert.Equal("CRM_PORTAL_CONTACT_LINKED", (await _app.Send(new GrantPortalAccountCommand(_contactId, "kh02"))).Error.Code);

        var profile = await AsPortal(() => _app.Send(new GetPortalProfileQuery()));
        Assert.True(profile.IsSuccess, profile.IsFailure ? profile.Error.Code : null);
        Assert.Equal(("KH01", "Công ty A", _contactId), (profile.Value.PartnerCode, profile.Value.PartnerName, profile.Value.ContactId));
        Assert.True(Assert.Single(profile.Value.Contacts).IsMe);

        var revoked = await _app.Send(new RevokePortalAccountCommand(granted.Value.Account.Id, V(granted.Value.RowVersion), "Nghỉ việc ở đối tác"));
        Assert.Equal("Revoked", revoked.Value.Account.Status);
        Assert.Equal("CRM_PORTAL_NOT_LINKED", (await AsPortal(() => _app.Send(new GetPortalProfileQuery()))).Error.Code);
        Assert.Equal("CASE_PORTAL_NOT_LINKED", (await AsPortal(() => _app.Send(new ListPortalCasesQuery(null)))).Error.Code);
        Assert.Single((await _app.Send(new ListPortalAccountsQuery(_customerId))).Value); // lịch sử liên kết giữ lại
        Assert.NotEqual(Guid.Empty, employeeUser.Id);
    }

    [Fact]
    public async Task Portal_case_is_received_by_staff_and_customer_sees_only_public_part_of_own_organization_cases()
    {
        await SeedAsync();
        Assert.True((await _app.Send(new GrantPortalAccountCommand(_contactId, "kh01"))).IsSuccess);

        // Khách hàng gửi hồ sơ: nháp, chưa tính SLA, ưu tiên mặc định = mức đầu danh mục.
        Assert.Equal(ErrorType.Validation, (await AsPortal(() => _app.Send(new CreatePortalCaseCommand("Khac", "x")))).Error.Type);
        var sent = await AsPortal(() => _app.Send(new CreatePortalCaseCommand("Phan_Anh", "Giao hàng chậm 3 ngày")));
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Code : null);
        Assert.Equal(("Draft", true), (sent.Value.Status, sent.Value.SubmittedByMe));
        Assert.True(Assert.Single(sent.Value.Activities).FromCustomer);

        // Hồ sơ nháp nhân viên đang ghi nhận thay và hồ sơ hạn chế của tổ chức không hiện trên cổng.
        var staffDraft = (await _app.Send(new CreateCaseCommand(_customerId, "Phan_Anh", "Thuong", null, "Gọi điện phản ánh"))).Value;
        var restricted = (await _app.Send(new CreateCaseCommand(_customerId, "Khieu_Nai", "Thuong", "Restricted", "Khiếu nại nhân sự"))).Value;
        Assert.True((await _app.Send(new ReceiveCaseCommand(restricted.Case.Id, V(restricted.RowVersion)))).IsSuccess);
        var list = (await AsPortal(() => _app.Send(new ListPortalCasesQuery(null)))).Value;
        Assert.Equal([sent.Value.Id], list.Select(c => c.Id));
        Assert.Equal(ErrorType.NotFound, (await AsPortal(() => _app.Send(new GetPortalCaseQuery(restricted.Case.Id)))).Error.Type);
        Assert.NotEqual(Guid.Empty, staffDraft.Case.Id);

        // Bên xử lý tiếp nhận (quyền ghi nhận hồ sơ bên ngoài), chỉnh ưu tiên ngay khi tiếp nhận → SLA bắt đầu.
        var staffView = (await _app.Send(new GetCaseQuery(sent.Value.Id))).Value;
        Assert.Equal((true, "Trần Liên Hệ"), (staffView.PortalSubmitted, staffView.PortalContactName));
        Assert.Contains(staffView.Activities[0].Id, staffView.RequesterActivityIds);
        _app.Permissions.Denied.Add(CasePermissions.CaseReceive);
        Assert.Equal("CASE_NOT_RECEIVABLE", (await _app.Send(new ReceiveCaseCommand(sent.Value.Id, V(staffView.RowVersion)))).Error.Code);
        _app.Permissions.Denied.Clear();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new ReceiveCaseCommand(sent.Value.Id, V(staffView.RowVersion), null, "Rat_Gap"))).Error.Type);
        var received = await _app.Send(new ReceiveCaseCommand(sent.Value.Id, V(staffView.RowVersion), null, "Thuong", null));
        Assert.True(received.IsSuccess, received.IsFailure ? received.Error.Code : null);
        Assert.Equal("Received", received.Value.Case.Status);
        Assert.NotNull(received.Value.Sla);

        // Xử lý: ghi chú và tệp nội bộ, tệp công khai, yêu cầu bổ sung (dừng SLA).
        var assigned = (await _app.Send(new AssignCaseCommand(sent.Value.Id, V(received.Value.RowVersion), _ownerEmployee, null))).Value;
        await _app.Send(new AddCaseActivityCommand(sent.Value.Id, "Note", "Kho trễ do thiếu xe"));
        var internalFile = (await _app.Send(new UploadCaseAttachmentCommand(sent.Value.Id, "bien-ban-noi-bo.pdf", Pdf("noi bo"), "Internal"))).Value;
        var publicFile = await _app.Send(new UploadCaseAttachmentCommand(sent.Value.Id, "lich-giao.pdf", Pdf("lich"), null));
        Assert.True(publicFile.IsSuccess, publicFile.IsFailure ? publicFile.Error.Code : null);
        Assert.Equal(2, publicFile.Value.Attachments.Count);
        _app.Clock.Now = _app.Clock.Now.AddMinutes(10);
        var waiting = (await _app.Send(new RequestCaseInfoCommand(sent.Value.Id, V(publicFile.Value.RowVersion), "Gửi ảnh phiếu giao hàng"))).Value;
        Assert.Equal("Waiting_Info", waiting.Case.Status);
        Assert.NotEqual(Guid.Empty, assigned.Case.Id);

        // Cổng: chỉ phần công khai – không có ghi chú/tệp nội bộ, không lộ tên nhân viên.
        var detail = (await AsPortal(() => _app.Send(new GetPortalCaseQuery(sent.Value.Id)))).Value;
        Assert.DoesNotContain(detail.Activities, a => a.Type == "Note");
        Assert.Contains(detail.Activities, a => a.Type == "Info_Request" && !a.FromCustomer && a.AuthorName is null);
        Assert.Equal(["lich-giao.pdf"], detail.Attachments.Select(a => a.FileName));
        Assert.True(detail.WaitingForInfo && detail.CanAddInfo && !detail.CanFeedback);
        var internalId = internalFile.Attachments.Single(a => a.Visibility == "Internal").Id;
        Assert.Equal(ErrorType.NotFound, (await AsPortal(() => _app.Send(new GetPortalAttachmentFileQuery(internalId)))).Error.Type);
        var download = await AsPortal(() => _app.Send(new GetPortalAttachmentFileQuery(detail.Attachments[0].Id)));
        Assert.True(download.IsSuccess, download.IsFailure ? download.Error.Code : null);
        Assert.Equal("lich-giao.pdf", download.Value.FileName);

        // Khách hàng bổ sung: tệp (luôn công khai) + nội dung → tiếp tục xử lý, SLA chạy lại.
        _app.Clock.Now = _app.Clock.Now.AddMinutes(30);
        var uploaded = await AsPortal(() => _app.Send(new UploadPortalAttachmentCommand(sent.Value.Id, "phieu-giao.pdf", Pdf("phieu"))));
        Assert.True(uploaded.IsSuccess, uploaded.IsFailure ? uploaded.Error.Code : null);
        Assert.Contains(uploaded.Value.Attachments, a => a.FileName == "phieu-giao.pdf" && a.FromCustomer && a.AuthorName == "Trần Liên Hệ");
        Assert.Equal(ErrorType.PreconditionFailed, (await AsPortal(() => _app.Send(new AddPortalMessageCommand(sent.Value.Id,
            V(Convert.ToBase64String(new byte[8])), "cũ")))).Error.Type); // If-Match sai
        var supplied = await AsPortal(() => _app.Send(new AddPortalMessageCommand(sent.Value.Id, V(uploaded.Value.RowVersion), "Đã gửi ảnh phiếu giao")));
        Assert.True(supplied.IsSuccess, supplied.IsFailure ? supplied.Error.Code : null);
        Assert.Equal("In_Progress", supplied.Value.Status);
        var after = (await _app.Send(new GetCaseQuery(sent.Value.Id))).Value;
        Assert.Contains(after.Sla!.Events, e => e.Type == "Resumed");
        var supply = after.Activities.Single(a => a.Type == "Info_Provided");
        Assert.Contains(supply.Id, after.RequesterActivityIds);

        // Đánh giá chỉ sau khi đóng.
        Assert.Equal("CASE_NOT_RESOLVED", (await AsPortal(() => _app.Send(new RecordPortalFeedbackCommand(sent.Value.Id, 5, null)))).Error.Code);
    }

    [Fact]
    public async Task Portal_notifications_email_the_submitting_contact_and_alert_the_customer_owner()
    {
        await SeedAsync();
        Assert.True((await _app.Send(new GrantPortalAccountCommand(_contactId, "kh01"))).IsSuccess);
        var sent = (await AsPortal(() => _app.Send(new CreatePortalCaseCommand("Phan_Anh", "Thiếu hàng {{Ten}} <b>gấp</b>")))).Value;

        // Hồ sơ mới từ cổng → thông báo cho người phụ trách khách hàng (chốt 2026-11-14).
        var ownerNotes = await Notifications(_ownerUser);
        Assert.Contains(ownerNotes, n => n.SourceType == "Case" && n.SourceId == sent.Id && n.Title.Contains("Trần Liên Hệ"));

        var staffView = (await _app.Send(new GetCaseQuery(sent.Id))).Value;
        var received = (await _app.Send(new ReceiveCaseCommand(sent.Id, V(staffView.RowVersion)))).Value;
        var assigned = (await _app.Send(new AssignCaseCommand(sent.Id, V(received.RowVersion), _ownerEmployee, null))).Value;
        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        Assert.True((await _app.Send(new RequestCaseInfoCommand(sent.Id, V(assigned.RowVersion), "Gửi số phiếu giao"))).IsSuccess);
        await _app.Send(new AddCaseActivityCommand(sent.Id, "Note", "Ghi chú nội bộ – không báo khách"));
        await _app.Send(new AddCaseActivityCommand(sent.Id, "Message", "Kho đang kiểm tra"));

        // Email tự động (không qua duyệt đợt) tới người liên hệ đã gửi: yêu cầu bổ sung + trao đổi công khai; ghi chú nội bộ không gửi.
        var mails = await _app.WithScope(async sp =>
        {
            var db = sp.GetRequiredService<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>();
            return await (from m in db.EmailMessages
                          join r in db.EmailRecipients on m.EmailRecipientId equals r.Id
                          join c in db.EmailCampaigns on m.EmailCampaignId equals c.Id
                          select new { m.RenderedSubject, m.RenderedBody, MessageStatus = m.Status, r.Address, r.ContactId, CampaignStatus = c.Status }).ToListAsync();
        });
        // B11 (SQ10, rà soát 2026-12-11): thêm thư xác nhận tiếp nhận hồ sơ.
        Assert.Equal(3, mails.Count);
        Assert.Contains(mails, m => m.RenderedSubject.Contains("đã tiếp nhận hồ sơ") && m.RenderedBody.Contains(sent.Number));
        Assert.All(mails, m => Assert.Equal(("lienhe@a.example", (Guid?)_contactId, "Queued", "Scheduled"),
            (m.Address, m.ContactId, m.MessageStatus.ToString(), m.CampaignStatus.ToString())));
        Assert.Contains(mails, m => m.RenderedSubject.Contains("đề nghị bổ sung") && m.RenderedBody.Contains("Gửi số phiếu giao"));
        Assert.Contains(mails, m => m.RenderedBody.Contains("Kho đang kiểm tra"));
        Assert.DoesNotContain(mails, m => m.RenderedBody.Contains("Ghi chú nội bộ"));

        // Thông báo trên cổng (mở trang hồ sơ của cổng, kiểm quyền theo liên kết người liên hệ).
        var portalNotes = await Notifications(_portalUser);
        Assert.Equal(3, portalNotes.Count(n => n.SourceType == "Portal_Case" && n.SourceId == sent.Id)); // tiếp nhận (B11), bổ sung, trao đổi
        var open = await AsPortal(() => _app.Send(new Ems.Modules.Communication.Application.Notifications.OpenNotificationQuery(portalNotes[0].Id)));
        Assert.True(open.Value.CanOpen);
    }

    private Task<List<Ems.Modules.Communication.Domain.Notification>> Notifications(Guid user) => _app.WithScope(sp =>
        sp.GetRequiredService<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>().Notifications
            .Where(n => n.UserId == user).OrderBy(n => n.CreatedAt).ToListAsync());

    [Fact]
    public void Requester_files_are_always_public()
    {
        var company = Guid.NewGuid();
        Assert.Equal(ErrorType.Validation, Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => CaseAttachment.Create(company, Guid.NewGuid(),
            Guid.NewGuid(), "a.pdf", CaseAttachmentVisibility.Internal, CaseAttachmentOrigin.Requester)).Error.Type);
        Assert.True(CaseAttachment.Create(company, Guid.NewGuid(), Guid.NewGuid(), "a.pdf", CaseAttachmentVisibility.Public, CaseAttachmentOrigin.Requester)
            .IsPublic);
    }

    public void Dispose() => _app.Dispose();
}
