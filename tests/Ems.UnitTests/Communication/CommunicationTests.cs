using System.Text;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Application;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Asset.Application.Certificates;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Application.Notifications;
using Ems.Modules.Communication.Application.Reports;
using Ems.Modules.Communication.Application.Sending;
using Ems.Modules.Communication.Application.Templates;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Roles;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Communication;

/// <summary>EML FR-EML-001..012, BR-EML-01..05, SQ07, SQ08, AC05, AC14, UAT-X-009/010; FR-EQC-011 nhắc hạn. Đồng hồ: 10/11/2026 10:00 giờ VN.</summary>
public sealed class CommunicationTests : IDisposable
{
    private readonly TestApp _app = new();
    private int _files;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task<Guid> Employee(string code, string? email = null) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, email ?? $"{code.ToLowerInvariant()}@nah.vn", null, null, null))).Value.Id;

    private async Task<EmailCampaignDto> Campaign(string subject = "Chào {{Employee_Name}}", string body = "<p>Xin chào {{Employee_Name}} ({{Employee_Code}})</p>") =>
        (await _app.Send(new CreateEmailCampaignCommand(null, subject, body))).Value;

    private async Task<EmailCampaignDto> Get(Guid id) => (await _app.Send(new GetEmailCampaignQuery(id))).Value.Campaign;

    private async Task<AddRecipientsResultDto> Add(Guid campaign, IReadOnlyList<Guid>? employees = null, Guid? department = null,
        IReadOnlyList<string>? addresses = null, IReadOnlyDictionary<string, string?>? values = null) =>
        (await _app.Send(new AddEmailRecipientsCommand(campaign, employees, department, addresses, values))).Value;

    private async Task<Result<EmailCampaignDto>> Freeze(Guid id) => await _app.Send(new FreezeEmailCampaignCommand(id, V((await Get(id)).RowVersion)));

    /// <summary>Chốt → SYS duyệt (bộ nguồn/kết quả thật) → xếp lịch.</summary>
    private async Task<EmailCampaignDto> Publish(Guid id, DateTimeOffset? at = null)
    {
        Assert.True((await Freeze(id)).IsSuccess);
        await _app.ApproveAsync("Email_Campaign", id);
        var scheduled = await _app.Send(new ScheduleEmailCampaignCommand(id, V((await Get(id)).RowVersion), at));
        Assert.True(scheduled.IsSuccess, scheduled.IsFailure ? scheduled.Error.Code : null);
        return scheduled.Value;
    }

    private Task<List<EmailMessage>> Messages(Guid campaign) => _app.Eml(db => db.EmailMessages.Where(m => m.EmailCampaignId == campaign).ToListAsync());

    private async Task<Guid> FileVersion(string content)
    {
        var document = (await _app.Send(new CreateDocumentCommand($"PL{++_files}", "Phiếu", "Phieu", "Noi_Bo"))).Value.Id;
        return (await _app.Send(new UploadDocumentVersionCommand(document, $"phieu{_files}.pdf", new MemoryStream(Encoding.UTF8.GetBytes("%PDF- " + content)),
            null, null))).Value.Id;
    }

    // ---- Mẫu ----

    [Fact]
    public async Task FR_EML_001_versions_are_controlled_and_campaign_copy_does_not_change_template()
    {
        var template = (await _app.Send(new CreateEmailTemplateCommand("TB-DT", "Thông báo đào tạo", "trn"))).Value;
        Assert.Equal("TRN", template.ModuleCode);

        var disallowed = await _app.Send(new CreateEmailTemplateVersionCommand(template.Id, "Lớp {{Course}}", "Chào {{Employee_Name}}", ["Employee_Name"]));
        Assert.Equal("EML_VARIABLE_NOT_ALLOWED", disallowed.Error.Code);

        var v1 = (await _app.Send(new CreateEmailTemplateVersionCommand(template.Id, "Lớp {{Course}}", "Chào {{Employee_Name}}", ["Employee_Name", "Course"]))).Value;
        var active = (await _app.Send(new ActivateEmailTemplateVersionCommand(v1.Id, V(v1.RowVersion)))).Value;
        Assert.Equal("EML_TEMPLATE_VERSION_NOT_DRAFT",
            (await _app.Send(new UpdateEmailTemplateVersionCommand(v1.Id, V(active.RowVersion), "x", "y", []))).Error.Code);

        var campaign = (await _app.Send(new CreateEmailCampaignCommand(v1.Id, null, null))).Value;
        Assert.Equal("Lớp {{Course}}", campaign.Subject);
        await _app.Send(new UpdateEmailCampaignCommand(campaign.Id, V(campaign.RowVersion), "Lớp {{Course}} – đổi giờ", "Chào {{Employee_Name}}"));
        Assert.Equal("Lớp {{Course}}", (await _app.Send(new GetEmailTemplateQuery(template.Id))).Value.Versions.Single().Subject);

        var v2 = (await _app.Send(new CreateEmailTemplateVersionCommand(template.Id, "Lớp mới", "Chào", []))).Value;
        await _app.Send(new ActivateEmailTemplateVersionCommand(v2.Id, V(v2.RowVersion)));
        var versions = (await _app.Send(new GetEmailTemplateQuery(template.Id))).Value.Versions;
        Assert.Equal(["Retired", "Active"], versions.Select(v => v.Status));
    }

    // ---- Người nhận, biến, tệp ----

    [Fact]
    public async Task FR_EML_004_department_is_frozen_to_people_and_bad_or_duplicate_addresses_are_reported()
    {
        var unit = (await _app.Send(new CreateDepartmentCommand("KN", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        foreach (var code in new[] { "NV01", "NV02" })
        {
            var e = await Employee(code);
            await _app.Send(new CreateAssignmentCommand(e, position, unit, true, new DateOnly(2025, 1, 1), null));
            await _app.ApproveAsync("Employee", e);
        }
        var campaign = await Campaign();

        var result = await Add(campaign.Id, department: unit, addresses: ["sai-dia-chi", "nv01@nah.vn"]);

        Assert.Equal((2, 1, 1), (result.Included, result.InvalidAddress, result.Duplicate));
        var nv01 = result.Recipients.First(r => r.Address == "nv01@nah.vn" && r.Status == "Included");
        Assert.Contains("\"Department_Name\":\"Khoa Nội\"", nv01.PersonalizationSnapshot);
    }

    [Fact]
    public async Task UAT_X_009_missing_variable_blocks_freeze_naming_person_and_variable()
    {
        var campaign = await Campaign("Lịch đào tạo", "Chào {{Employee_Name}}, khai giảng {{Start_Date}}");
        var added = await Add(campaign.Id, [await Employee("NV01"), await Employee("NV02")]);
        var first = added.Recipients.Single(r => r.Address == "nv01@nah.vn");
        await _app.Send(new SetEmailRecipientValuesCommand(campaign.Id, first.Id, new Dictionary<string, string?> { ["Start_Date"] = "15/11/2026" }));

        var freeze = await Freeze(campaign.Id);

        Assert.Equal("EML_MISSING_VARIABLES", freeze.Error.Code);
        Assert.Equal(["Start_Date"], freeze.Error.FieldErrors!["nv02@nah.vn"]);
        Assert.False(freeze.Error.FieldErrors.ContainsKey("nv01@nah.vn"));

        var preview = (await _app.Send(new PreviewEmailCampaignCommand(campaign.Id, first.Id))).Value.Single();
        Assert.Equal("Chào Nhân viên NV01, khai giảng 15/11/2026", preview.Body);
    }

    [Fact]
    public async Task UAT_X_010_personal_attachment_goes_only_to_its_owner()
    {
        var campaign = await Campaign("Phiếu lương", "Gửi {{Employee_Name}}");
        var added = await Add(campaign.Id, [await Employee("NV01"), await Employee("NV02")]);
        var one = added.Recipients.Single(r => r.Address == "nv01@nah.vn");
        var two = added.Recipients.Single(r => r.Address == "nv02@nah.vn");
        await _app.Send(new AddEmailAttachmentCommand(campaign.Id, await FileVersion("NV01"), one.Id));
        await _app.Send(new AddEmailAttachmentCommand(campaign.Id, await FileVersion("NV02"), two.Id));

        await Publish(campaign.Id);
        await _app.RunEmailOutboxAsync();

        var first = _app.Email.Sent.Single(e => e.To == "nv01@nah.vn");
        var second = _app.Email.Sent.Single(e => e.To == "nv02@nah.vn");
        Assert.Equal("%PDF- NV01", Encoding.UTF8.GetString(Assert.Single(first.Attachments).Content));
        Assert.Equal("%PDF- NV02", Encoding.UTF8.GetString(Assert.Single(second.Attachments).Content));
        Assert.All(await Messages(campaign.Id), m => Assert.Contains("checksum", m.AttachmentSnapshot!));
    }

    [Fact]
    public async Task FR_EML_005_attachment_outside_download_permission_or_shared_externally_is_blocked()
    {
        var campaign = await Campaign("Tài liệu", "Gửi {{Email}}");
        await Add(campaign.Id, addresses: ["doitac@ngoai.vn"]);
        var file = await FileVersion("x");

        _app.Permissions.Denied.Add(DocumentPermissions.Download);
        Assert.Equal("EML_ATTACHMENT_NOT_ALLOWED", (await _app.Send(new AddEmailAttachmentCommand(campaign.Id, file, null))).Error.Code);

        _app.Permissions.Denied.Remove(DocumentPermissions.Download);
        await _app.Send(new AddEmailAttachmentCommand(campaign.Id, file, null));
        _app.Permissions.Denied.Add(CommunicationPermissions.CampaignShareExternal);
        Assert.Equal("EML_EXTERNAL_SHARING_NOT_ALLOWED", (await Freeze(campaign.Id)).Error.Code);
    }

    // ---- Duyệt, gửi, theo dõi ----

    [Fact]
    public async Task SQ07_full_flow_sends_personalized_html_encoded_mail_and_completes_campaign()
    {
        var campaign = await Campaign();
        var nv01 = await Employee("NV01");
        await _app.Hr(async db =>
        {
            var e = await db.Employees.SingleAsync(x => x.Id == nv01);
            db.Entry(e).Property(x => x.Name).CurrentValue = "An <b>"; // dữ liệu hồ sơ có ký tự HTML
            return await db.SaveChangesAsync();
        });
        await Add(campaign.Id, [nv01, await Employee("NV02")]);

        var scheduled = await Publish(campaign.Id);
        Assert.Equal("Scheduled", scheduled.Status);
        Assert.NotNull((await Get(campaign.Id)).ApprovedContentHash);
        await _app.RunEmailOutboxAsync();

        Assert.Equal(2, _app.Email.Sent.Count);
        Assert.Contains("Nhân viên NV02 (NV02)", _app.Email.Sent.Single(e => e.To == "nv02@nah.vn").HtmlBody);
        var first = _app.Email.Sent.Single(e => e.To == "nv01@nah.vn");
        Assert.Contains("An &lt;b&gt;", first.HtmlBody);   // giá trị biến không chèn được thẻ HTML
        Assert.Equal("Chào An <b>", first.Subject);         // tiêu đề là văn bản thuần
        Assert.All(await Messages(campaign.Id), m => Assert.Equal(EmailMessageStatus.Accepted_By_Provider, m.Status));
        Assert.Equal("Completed", (await Get(campaign.Id)).Status);
        Assert.Equal(2, await _app.Eml(db => db.EmailAttempts.CountAsync(a => a.Result == EmailAttemptResult.Accepted)));
    }

    [Fact]
    public async Task FR_EML_007_change_after_approval_invalidates_it()
    {
        var campaign = await Campaign();
        await Add(campaign.Id, [await Employee("NV01")]);
        await Freeze(campaign.Id);
        await _app.ApproveAsync("Email_Campaign", campaign.Id);
        Assert.Equal("Approved", (await Get(campaign.Id)).Status);

        await Add(campaign.Id, [await Employee("NV02")]); // không âm thầm bổ sung người sau phê duyệt

        var after = await Get(campaign.Id);
        Assert.Equal(("Draft", (string?)null), (after.Status, after.ApprovedContentHash));
        Assert.Equal("EML_CAMPAIGN_NOT_APPROVED",
            (await _app.Send(new ScheduleEmailCampaignCommand(campaign.Id, V(after.RowVersion), null))).Error.Code);
        Assert.Equal("EML_CAMPAIGN_NOT_FROZEN", (await _app.Send(new SubmitEmailCampaignCommand(campaign.Id))).Error.Code);
    }

    [Fact]
    public async Task FR_EML_008_scheduled_mail_waits_and_cancel_before_start_sends_nothing()
    {
        var campaign = await Campaign();
        await Add(campaign.Id, [await Employee("NV01"), await Employee("NV02")]);
        var scheduled = await Publish(campaign.Id, _app.Clock.Now.AddHours(2));
        Assert.Equal(_app.Clock.Now.AddHours(2), scheduled.ScheduledAt);

        Assert.Equal(0, await _app.RunEmailOutboxAsync()); // chưa tới giờ

        var cancel = (await _app.Send(new CancelEmailCampaignCommand(campaign.Id, V(scheduled.RowVersion)))).Value;
        Assert.Equal((2, 0), (cancel.CancelledMessages, cancel.AlreadyStarted));
        _app.Clock.Now = _app.Clock.Now.AddHours(3);
        await _app.RunEmailOutboxAsync();
        Assert.Empty(_app.Email.Sent);
        Assert.All(await Messages(campaign.Id), m => Assert.Equal(EmailMessageStatus.Cancelled, m.Status));
    }

    [Fact]
    public async Task FR_EML_011_transient_failures_retry_up_to_limit_then_fail()
    {
        var campaign = await Campaign();
        await Add(campaign.Id, [await Employee("NV01")]);
        await Publish(campaign.Id);
        for (var i = 0; i < 3; i++) _app.Email.Results.Enqueue(EmailSendOutcome.TransientFailure);

        await _app.RunEmailOutboxAsync();
        Assert.Equal(EmailMessageStatus.Retry_Scheduled, (await Messages(campaign.Id)).Single().Status);
        await _app.RunEmailOutboxAsync();
        await _app.RunEmailOutboxAsync();

        var message = (await Messages(campaign.Id)).Single();
        Assert.Equal(EmailMessageStatus.Failed, message.Status);
        Assert.Equal(3, _app.Email.Sent.Count);
        Assert.Equal([1, 2, 3], (await _app.Send(new ListEmailAttemptsQuery(message.Id))).Value.Select(a => a.AttemptNumber));
        Assert.Equal(0, await _app.RunEmailOutboxAsync()); // việc Outbox đã Failed, không gửi thêm
    }

    [Fact]
    public async Task SQ08_unknown_result_waits_for_reconciliation_and_is_not_resent_automatically()
    {
        var campaign = await Campaign();
        await Add(campaign.Id, [await Employee("NV01")]);
        await Publish(campaign.Id);
        _app.Email.Results.Enqueue(EmailSendOutcome.Unknown);

        await _app.RunEmailOutboxAsync();
        await _app.RunEmailOutboxAsync();

        var message = (await Messages(campaign.Id)).Single();
        Assert.Equal(EmailMessageStatus.Unknown, message.Status);
        Assert.Single(_app.Email.Sent);
        Assert.Equal("Scheduled", (await Get(campaign.Id)).Status); // chưa hoàn tất khi còn thư chờ đối soát
        var report = (await _app.Send(new GetEmailReportQuery(null, null, false))).Value;
        Assert.Equal(message.Id, Assert.Single(report.NeedsReconciliation).MessageId);

        // Người vận hành tra nhà cung cấp: chưa nhận → cho gửi lại.
        var dto = (await _app.Send(new ListEmailMessagesQuery(campaign.Id, new PageRequest(), null))).Value.Items.Single();
        var reconciled = await _app.Send(new ReconcileEmailMessageCommand(message.Id, V(dto.RowVersion), EmailMessageStatus.Queued, "Nhà cung cấp xác nhận chưa nhận"));
        Assert.Equal("Queued", reconciled.Value.Status);
        await _app.RunEmailOutboxAsync();

        Assert.Equal(2, _app.Email.Sent.Count);
        Assert.Equal(EmailMessageStatus.Accepted_By_Provider, (await Messages(campaign.Id)).Single().Status);
        Assert.Equal("Completed", (await Get(campaign.Id)).Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Reconcile" && a.BeforeAfter!.Contains("chưa nhận"))));
    }

    [Fact]
    public async Task AC14_message_left_in_sending_after_crash_becomes_unknown()
    {
        var campaign = await Campaign();
        await Add(campaign.Id, [await Employee("NV01")]);
        await Publish(campaign.Id);
        var id = (await Messages(campaign.Id)).Single().Id;
        await _app.Eml(async db =>
        {
            (await db.EmailMessages.SingleAsync(m => m.Id == id)).BeginSending(); // tiến trình chết sau khi bắt đầu gửi
            return await db.SaveChangesAsync();
        });

        var outcome = await _app.WithScope(sp => sp.GetRequiredService<EmailDispatcher>().SendAsync(id, CancellationToken.None));

        Assert.Equal(DispatchOutcome.NeedsReconciliation, outcome);
        Assert.Empty(_app.Email.Sent);
        Assert.Equal(EmailMessageStatus.Unknown, (await Messages(campaign.Id)).Single().Status);
    }

    [Fact]
    public async Task FR_EML_006_test_send_is_marked_and_does_not_complete_main_campaign()
    {
        var campaign = await Campaign();
        var recipient = (await Add(campaign.Id, [await Employee("NV01")])).Recipients.Single();

        var test = await _app.Send(new TestSendEmailCampaignCommand(campaign.Id, recipient.Id, "nguoisoan@nah.vn"));
        await _app.RunEmailOutboxAsync();

        Assert.StartsWith("[GỬI THỬ] Chào Nhân viên NV01", test.Value.RenderedSubject);
        Assert.Equal("nguoisoan@nah.vn", Assert.Single(_app.Email.Sent).To);
        Assert.Equal("Draft", (await Get(campaign.Id)).Status);
        Assert.True((await Freeze(campaign.Id)).IsSuccess); // người nhận thử không thuộc ảnh chụp
        var detail = (await _app.Send(new GetEmailCampaignQuery(campaign.Id))).Value;
        Assert.Equal(1, detail.Recipients["Test"]);
    }

    // ---- Thông báo nội bộ và nhắc hạn ----

    [Fact]
    public async Task FR_EML_012_notifications_are_deduplicated_listed_and_open_only_with_current_permission()
    {
        var user = _app.User.UserId;
        var source = Guid.NewGuid();
        var publish = () => _app.WithScope(sp => sp.GetRequiredService<INotificationPublisher>()
            .PublishAsync(new NotificationRequest([user], "Equipment", source, "Thiết bị cần kiểm tra", "TEST:1")));

        Assert.Equal(1, await publish());
        Assert.Equal(0, await publish());
        var mine = (await _app.Send(new ListMyNotificationsQuery(new PageRequest(), UnreadOnly: true))).Value;
        var item = Assert.Single(mine.Items);

        Assert.NotNull((await _app.Send(new MarkNotificationReadCommand(item.Id))).Value.ReadAt);
        Assert.Empty((await _app.Send(new ListMyNotificationsQuery(new PageRequest(), UnreadOnly: true))).Value.Items);

        _app.Permissions.Denied.Add(AssetPermissions.Equipment.Read);
        Assert.False((await _app.Send(new OpenNotificationQuery(item.Id))).Value.CanOpen);

        _app.User.UserId = Guid.NewGuid(); // người khác không thấy thông báo của tôi
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new OpenNotificationQuery(item.Id))).Error.Type);
    }

    [Fact]
    public async Task Notifications_are_grouped_by_source_counted_unread_per_group_and_marked_read_all_or_per_group()
    {
        var user = _app.User.UserId;
        async Task Publish(string sourceType, string key) => await _app.WithScope(sp => sp.GetRequiredService<INotificationPublisher>()
            .PublishAsync(new NotificationRequest([user], sourceType, Guid.NewGuid(), $"Thông báo {key}", key)));
        await Publish("Equipment_Certificate", "G:1");
        await Publish("Equipment_Certificate", "G:2");
        await Publish("Document", "G:3");
        await Publish("Shift_Swap_Request", "G:4");
        await Publish("Loai_Moi_Chua_Khai_Bao", "G:5"); // loại nguồn chưa khai báo → nhóm Khác

        var summary = (await _app.Send(new GetMyNotificationSummaryQuery())).Value;
        Assert.Equal(5, summary.Unread);
        Assert.Equal(2, summary.UnreadByCategory[NotificationCategories.Equipment]);
        Assert.Equal(1, summary.UnreadByCategory[NotificationCategories.Document]);
        Assert.Equal(1, summary.UnreadByCategory[NotificationCategories.Schedule]);
        Assert.Equal(1, summary.UnreadByCategory[NotificationCategories.Other]);
        Assert.Equal(0, summary.UnreadByCategory[NotificationCategories.Case]); // đủ mọi nhóm, kể cả 0

        var equipment = (await _app.Send(new ListMyNotificationsQuery(new PageRequest(), false, Category: NotificationCategories.Equipment))).Value;
        Assert.Equal(2, equipment.TotalCount);
        Assert.All(equipment.Items, n => Assert.Equal(NotificationCategories.Equipment, n.Category));
        var other = Assert.Single((await _app.Send(new ListMyNotificationsQuery(new PageRequest(), false, Category: NotificationCategories.Other))).Value.Items);
        Assert.Equal("Loai_Moi_Chua_Khai_Bao", other.SourceType);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new ListMyNotificationsQuery(new PageRequest(), false, Category: "Sai"))).Error.Type);

        Assert.Equal(2, (await _app.Send(new MarkAllNotificationsReadCommand(NotificationCategories.Equipment))).Value);
        Assert.Equal(3, (await _app.Send(new GetMyNotificationSummaryQuery())).Value.Unread);
        Assert.Equal(3, (await _app.Send(new MarkAllNotificationsReadCommand())).Value);
        Assert.Equal(0, (await _app.Send(new GetMyNotificationSummaryQuery())).Value.Unread);
        Assert.Equal(0, (await _app.Send(new MarkAllNotificationsReadCommand())).Value); // gọi lại: không còn gì
    }

    [Fact]
    public async Task Retention_removes_only_notifications_read_more_than_twelve_months_ago()
    {
        var user = _app.User.UserId;
        var now = _app.Clock.Now;
        await _app.Eml(async db =>
        {
            Notification Make(string key, DateTimeOffset? readAt)
            {
                var n = Notification.Create(_app.User.CompanyId, user, "Document", Guid.NewGuid(), $"Thông báo {key}", key);
                if (readAt is { } at) n.MarkRead(at);
                db.Notifications.Add(n);
                return n;
            }
            Make("R:old", now.AddMonths(-13));      // đã đọc 13 tháng trước → dọn
            Make("R:recent", now.AddMonths(-11));   // đã đọc 11 tháng trước → giữ
            Make("R:unread", null);                 // chưa đọc (dù cũ) → giữ
            return await db.SaveChangesAsync();
        });

        var removed = await _app.WithScope(sp => sp.GetRequiredService<NotificationRetention>().RunAsync(CancellationToken.None));

        Assert.Equal(1, removed);
        Assert.Equal(["R:recent", "R:unread"], (await _app.Eml(db => db.Notifications.Select(n => n.DeduplicationKey).OrderBy(k => k).ToListAsync())).ToArray());
        Assert.Equal(0, await _app.WithScope(sp => sp.GetRequiredService<NotificationRetention>().RunAsync(CancellationToken.None))); // chạy lại không xóa thêm
    }

    [Fact]
    public async Task FR_EQC_011_reminder_once_per_certificate_milestone_and_recipient_and_skips_covered_certificates()
    {
        var eqm = await _app.Sec(async db =>
        {
            var role = Role.Create(_app.User.CompanyId, "EQM", "Quản lý thiết bị");
            var user = User.Create(_app.User.CompanyId, "eqm", UserType.Service, null, null);
            db.Roles.Add(role);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            db.UserRoles.Add(UserRole.Create(_app.User.CompanyId, user.Id, role.Id, RoleScopeType.Company, null, _app.Clock.Now.AddDays(-1), null));
            await db.SaveChangesAsync();
            return user.Id;
        });
        var type = (await _app.Send(new CreateEquipmentTypeCommand("MTH", "Máy thở"))).Value.Id;
        async Task<Guid> Certified(string code, DateOnly validTo)
        {
            var equipment = (await _app.Send(new CreateEquipmentCommand(type, code, code, null, null))).Value.Id;
            await _app.ApproveAsync("Equipment", equipment);
            var certificate = (await _app.Send(new CreateEquipmentCertificateCommand(equipment, null, new CertificateContent(
                EquipmentCertificateKind.Calibration, "HC-" + code, "TT", new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 1),
                EquipmentCertificateTimeBasis.Date_Only, new DateOnly(2025, 1, 1), validTo, null, null, false)))).Value.Id;
            await _app.Asset(async db =>
            {
                var c = await db.EquipmentCertificates.SingleAsync(x => x.Id == certificate);
                c.Verify(Guid.NewGuid(), EquipmentCertificateVerificationStatus.Verified, EquipmentCertificateAcceptanceResult.Accepted, 1, 1);
                c.Activate();
                return await db.SaveChangesAsync();
            });
            return certificate;
        }

        var soon = await Certified("TB01", new DateOnly(2026, 11, 15));    // còn 5 ngày → mốc 7
        await Certified("TB02", new DateOnly(2027, 6, 1));                 // còn xa
        var covered = await Certified("TB03", new DateOnly(2026, 11, 20));
        var tb03 = await _app.Asset(db => db.EquipmentCertificates.Where(c => c.Id == covered).Select(c => c.EquipmentId).SingleAsync());
        await _app.Asset(async db =>
        {
            var next = EquipmentCertificate.Create(_app.User.CompanyId, tb03, covered, new CertificateContent(EquipmentCertificateKind.Calibration, "HC-TB03-2",
                "TT", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 1), EquipmentCertificateTimeBasis.Date_Only, new DateOnly(2026, 11, 21),
                new DateOnly(2027, 11, 20), null, null, false));
            next.Verify(Guid.NewGuid(), EquipmentCertificateVerificationStatus.Verified, EquipmentCertificateAcceptanceResult.Accepted, 1, 1);
            next.Activate();
            db.EquipmentCertificates.Add(next);
            return await db.SaveChangesAsync();
        });

        var run = () => _app.WithScope(sp => sp.GetRequiredService<CertificateReminderService>().RunAsync(CancellationToken.None));
        Assert.Equal(1, await run());
        Assert.Equal(0, await run()); // chạy lại không tạo trùng

        var notification = await _app.Eml(db => db.Notifications.SingleAsync());
        Assert.Equal((eqm, "Equipment_Certificate", soon), (notification.UserId, notification.SourceType, notification.SourceId));
        Assert.Contains("15/11/2026", notification.Title);
        Assert.EndsWith(":7:" + eqm.ToString("N"), notification.DeduplicationKey);
    }

    public void Dispose() => _app.Dispose();
}
