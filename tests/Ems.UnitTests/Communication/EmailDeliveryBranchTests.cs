using System.Text;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Application.Sending;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Communication;

/// <summary>
/// Rà soát luồng 2026-12-11 – SQ08/AC14/SQ07: A7 (cửa sổ thử lại tính từ giờ hẹn, hết lượt → Failed, đợt gửi kết thúc), B12 (số lần thử sau Unknown),
/// B13 (lỗi vĩnh viễn, tệp đính kèm không đọc được, đợt gửi bị từ chối/trả lại, sai mã băm khi hẹn). Đồng hồ: 10/11/2026 10:00 giờ VN.
/// </summary>
public sealed class EmailDeliveryBranchTests : IDisposable
{
    private readonly TestApp _app = new();

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task<Guid> Employee(string code) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, $"{code.ToLowerInvariant()}@nah.vn", null, null, null))).Value.Id;

    private async Task<EmailCampaignDto> NewCampaign(params string[] employees)
    {
        var campaign = (await _app.Send(new CreateEmailCampaignCommand(null, "Chào {{Employee_Name}}", "<p>Xin chào {{Employee_Name}}</p>"))).Value;
        var ids = new List<Guid>();
        foreach (var code in employees) ids.Add(await Employee(code));
        await _app.Send(new AddEmailRecipientsCommand(campaign.Id, ids, null, null, null));
        return campaign;
    }

    private async Task<EmailCampaignDto> Get(Guid id) => (await _app.Send(new GetEmailCampaignQuery(id))).Value.Campaign;

    private async Task<Result<EmailCampaignDto>> Freeze(Guid id) => await _app.Send(new FreezeEmailCampaignCommand(id, V((await Get(id)).RowVersion)));

    private async Task<EmailCampaignDto> Publish(Guid id, DateTimeOffset? at = null)
    {
        Assert.True((await Freeze(id)).IsSuccess);
        await _app.ApproveAsync("Email_Campaign", id);
        var scheduled = await _app.Send(new ScheduleEmailCampaignCommand(id, V((await Get(id)).RowVersion), at));
        Assert.True(scheduled.IsSuccess, scheduled.IsFailure ? scheduled.Error.Code : null);
        return scheduled.Value;
    }

    private Task<List<EmailMessage>> Messages(Guid campaign) => _app.Eml(db => db.EmailMessages.Where(m => m.EmailCampaignId == campaign).ToListAsync());

    private Task<List<string>> OutboxStates() => _app.Sys(db => db.OutboxEvents.Where(e => e.Payload.Contains("\"EmailMessageQueued\""))
        .Select(e => e.State).ToListAsync());

    // ---- A7: cửa sổ thử lại tính từ giờ hẹn ----

    [Fact]
    public async Task A7_1_mail_scheduled_48_hours_ahead_with_transient_failure_is_retried_within_window_from_send_time()
    {
        var campaign = await NewCampaign("NV01");
        var sendAt = _app.Clock.Now.AddHours(48);
        await Publish(campaign.Id, sendAt);
        _app.Email.Results.Enqueue(EmailSendOutcome.TransientFailure);

        _app.Clock.Now = sendAt; // tới giờ hẹn: 48 giờ sau lúc tạo việc Outbox
        await _app.RunEmailOutboxAsync();

        // Trước khi sửa: cửa sổ 24 giờ tính từ lúc tạo → việc Failed ngay, thư kẹt Retry_Scheduled.
        Assert.Equal(EmailMessageStatus.Retry_Scheduled, (await Messages(campaign.Id)).Single().Status);
        Assert.Equal(["Retry"], await OutboxStates());

        _app.Clock.Now = sendAt.AddMinutes(1);
        await _app.RunEmailOutboxAsync();

        Assert.Equal(EmailMessageStatus.Accepted_By_Provider, (await Messages(campaign.Id)).Single().Status);
        Assert.Equal("Completed", (await Get(campaign.Id)).Status);
        Assert.Equal(2, _app.Email.Sent.Count);
    }

    [Fact]
    public async Task A7_2_retry_window_exhausted_fails_the_mail_and_lets_the_campaign_finish_without_resending()
    {
        var campaign = await NewCampaign("NV01", "NV02");
        var sendAt = _app.Clock.Now.AddHours(48);
        await Publish(campaign.Id, sendAt);
        _app.Clock.Now = sendAt;
        _app.Email.Results.Enqueue(EmailSendOutcome.TransientFailure); // NV01 (hoặc NV02) lỗi tạm thời; thư còn lại được nhận
        await _app.RunEmailOutboxAsync();
        var waiting = (await Messages(campaign.Id)).Single(m => m.Status == EmailMessageStatus.Retry_Scheduled);
        Assert.Equal("Scheduled", (await Get(campaign.Id)).Status);

        // Lần thử kế tiếp sau hơn 24 giờ kể từ giờ hẹn vẫn lỗi tạm thời (còn lượt theo Email:MaxAttempts nhưng hết cửa sổ Outbox).
        _app.Clock.Now = sendAt.AddHours(25);
        _app.Email.Results.Enqueue(EmailSendOutcome.TransientFailure);
        await _app.RunEmailOutboxAsync();

        var failed = (await Messages(campaign.Id)).Single(m => m.Id == waiting.Id);
        Assert.Equal(EmailMessageStatus.Failed, failed.Status);
        Assert.Equal("Completed", (await Get(campaign.Id)).Status); // đợt gửi kết thúc được
        Assert.Contains("Failed", await OutboxStates());
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Retry_Exhausted" && a.ResourceId == waiting.Id)));

        var sent = _app.Email.Sent.Count;
        _app.Clock.Now = sendAt.AddHours(30);
        Assert.Equal(0, await _app.RunEmailOutboxAsync()); // không tự gửi lại
        Assert.Equal(sent, _app.Email.Sent.Count);
    }

    [Fact]
    public void A7_retry_window_starts_at_the_scheduled_time_not_at_creation()
    {
        var created = new DateTimeOffset(2026, 11, 10, 3, 0, 0, TimeSpan.Zero);
        var sendAt = created.AddHours(48);
        var scheduled = new ClaimedOutboxEvent(Guid.NewGuid(), Guid.NewGuid(), "Email_Message", Guid.NewGuid(),
            "{\"eventType\":\"EmailMessageQueued\",\"notBefore\":\"" + sendAt.ToString("O") + "\",\"data\":{}}", created, null);
        var immediate = new ClaimedOutboxEvent(Guid.NewGuid(), Guid.NewGuid(), "X", Guid.NewGuid(), """{"eventType":"X","notBefore":null}""", created, null);
        var settings = new OutboxOptions { MaxRetryWindowHours = 24 };

        Assert.Equal(sendAt, scheduled.RetryWindowStart);
        Assert.False(OutboxRetryWindow.IsExhausted(scheduled, sendAt.AddHours(1), settings));
        Assert.True(OutboxRetryWindow.IsExhausted(scheduled, sendAt.AddHours(25), settings));
        Assert.Equal(created, immediate.RetryWindowStart); // không hẹn → tính từ lúc tạo (giữ hành vi cũ)
        Assert.True(OutboxRetryWindow.IsExhausted(immediate, created.AddHours(25), settings));
    }

    [Fact]
    public void A7_give_up_moves_waiting_mail_to_failed_and_interrupted_mail_to_unknown_only()
    {
        var waiting = EmailMessage.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "s", "b", null, DateTimeOffset.UnixEpoch);
        Assert.True(waiting.GiveUp());
        Assert.Equal(EmailMessageStatus.Failed, waiting.Status);

        var sending = EmailMessage.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "s", "b", null, DateTimeOffset.UnixEpoch);
        sending.BeginSending();
        Assert.True(sending.GiveUp());
        Assert.Equal(EmailMessageStatus.Unknown, sending.Status); // có thể dịch vụ đã nhận → đối soát, không gửi lại

        var accepted = EmailMessage.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "s", "b", null, DateTimeOffset.UnixEpoch);
        accepted.BeginSending();
        accepted.Accepted("<id>");
        Assert.False(accepted.GiveUp()); // đã có kết quả → giữ nguyên
        Assert.Equal(EmailMessageStatus.Accepted_By_Provider, accepted.Status);
    }

    [Fact]
    public void Outbox_options_require_handler_timeout_below_lease()
    {
        var validator = new OutboxOptionsValidator();
        Assert.True(validator.Validate(null, new OutboxOptions()).Succeeded); // mặc định 60 < 120
        Assert.True(validator.Validate(null, new OutboxOptions { HandlerTimeoutSeconds = 120, LeaseSeconds = 120 }).Failed);
        Assert.True(validator.Validate(null, new OutboxOptions { HandlerTimeoutSeconds = 300, LeaseSeconds = 120 }).Failed);
    }

    // ---- B12: số lần thử sau Unknown ----

    [Fact]
    public async Task B12_attempt_numbers_stay_unique_after_interrupted_send_and_reconciliation()
    {
        var campaign = await NewCampaign("NV01");
        await Publish(campaign.Id);
        _app.Email.Results.Enqueue(EmailSendOutcome.TransientFailure);
        await _app.RunEmailOutboxAsync(); // lần 1: lỗi tạm thời
        var id = (await Messages(campaign.Id)).Single().Id;
        await _app.Eml(async db =>
        {
            (await db.EmailMessages.SingleAsync(m => m.Id == id)).BeginSending(); // lần 2 chết giữa chừng
            return await db.SaveChangesAsync();
        });
        await _app.WithScope(sp => sp.GetRequiredService<EmailDispatcher>().SendAsync(id, CancellationToken.None)); // phát hiện → Unknown

        var row = (await _app.Send(new ListEmailMessagesQuery(campaign.Id, new Ems.BuildingBlocks.Application.Paging.PageRequest(), null))).Value.Items.Single();
        await _app.Send(new ReconcileEmailMessageCommand(id, V(row.RowVersion), EmailMessageStatus.Queued, "Nhà cung cấp xác nhận chưa nhận"));
        await _app.RunEmailOutboxAsync(); // lần 3: gửi lại sau đối soát

        var numbers = (await _app.Send(new ListEmailAttemptsQuery(id))).Value.Select(a => a.AttemptNumber).ToList();
        Assert.Equal([1, 2, 3], numbers);
    }

    // ---- B13: nhánh chưa có test ----

    [Fact]
    public async Task B13_AC14_permanent_failure_fails_the_mail_without_retry()
    {
        var campaign = await NewCampaign("NV01");
        await Publish(campaign.Id);
        _app.Email.Results.Enqueue(EmailSendOutcome.PermanentFailure);

        await _app.RunEmailOutboxAsync();
        await _app.RunEmailOutboxAsync();

        Assert.Equal(EmailMessageStatus.Failed, (await Messages(campaign.Id)).Single().Status);
        Assert.Single(_app.Email.Sent);
        Assert.Equal(["Done"], await OutboxStates());
        Assert.Equal("Completed", (await Get(campaign.Id)).Status);
    }

    [Fact]
    public async Task B13_SQ08_unreadable_attachment_fails_the_mail_without_calling_the_provider()
    {
        var campaign = await NewCampaign("NV01");
        var document = (await _app.Send(new CreateDocumentCommand("PL1", "Phiếu", "Phieu", "Noi_Bo"))).Value.Id;
        var file = (await _app.Send(new UploadDocumentVersionCommand(document, "phieu.pdf", new MemoryStream(Encoding.UTF8.GetBytes("%PDF- noi dung")),
            null, null))).Value.Id;
        Assert.True((await _app.Send(new AddEmailAttachmentCommand(campaign.Id, file, null))).IsSuccess);
        await Publish(campaign.Id);
        foreach (var path in Directory.EnumerateFiles(_app.FileRoot, "*", SearchOption.AllDirectories)) // tệp trong kho bị hỏng sau khi hẹn gửi
        {
            File.SetAttributes(path, FileAttributes.Normal);
            await File.WriteAllTextAsync(path, "hong");
        }

        await _app.RunEmailOutboxAsync();

        Assert.Empty(_app.Email.Sent);
        var message = (await Messages(campaign.Id)).Single();
        Assert.Equal(EmailMessageStatus.Failed, message.Status);
        var attempt = Assert.Single((await _app.Send(new ListEmailAttemptsQuery(message.Id))).Value);
        Assert.Equal(("Permanent_Failure", "ATTACHMENT_UNAVAILABLE"), (attempt.Result, attempt.ProviderResponseCode));
    }

    [Theory]
    [InlineData(WorkflowOutcome.Rejected)]
    [InlineData(WorkflowOutcome.Returned)]
    public async Task B13_SQ07_rejected_or_returned_campaign_goes_back_to_draft_and_cannot_be_scheduled(WorkflowOutcome outcome)
    {
        var campaign = await NewCampaign("NV01");
        Assert.True((await Freeze(campaign.Id)).IsSuccess);
        await _app.WithScope(async sp =>
        {
            var provider = sp.GetServices<IWorkflowResourceProvider>().Single(p => p.ResourceType == "Email_Campaign");
            var snapshot = await provider.GetSnapshotAsync(campaign.Id);
            var handler = sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Email_Campaign");
            await handler.ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), "Email_Campaign", campaign.Id, snapshot.Value.Version, outcome));
            return 0;
        });

        var after = await Get(campaign.Id);
        Assert.Equal(("Draft", (string?)null), (after.Status, after.ApprovedContentHash));
        Assert.Equal("EML_CAMPAIGN_NOT_APPROVED", (await _app.Send(new ScheduleEmailCampaignCommand(campaign.Id, V(after.RowVersion), null))).Error.Code);
        Assert.Empty(await Messages(campaign.Id));
    }

    [Fact]
    public async Task B13_BR_EML_02_content_hash_mismatch_at_schedule_is_blocked()
    {
        var campaign = await NewCampaign("NV01");
        Assert.True((await Freeze(campaign.Id)).IsSuccess);
        await _app.ApproveAsync("Email_Campaign", campaign.Id);
        // Nội dung bị đổi sau khi duyệt mà không qua MarkChanged (vd sửa thẳng CSDL) → hash hiện tại khác hash đã duyệt.
        await _app.Eml(async db =>
        {
            var row = await db.EmailCampaigns.SingleAsync(c => c.Id == campaign.Id);
            db.Entry(row).Property(c => c.Body).CurrentValue = "<p>Nội dung khác</p>";
            return await db.SaveChangesAsync();
        });

        var result = await _app.Send(new ScheduleEmailCampaignCommand(campaign.Id, V((await Get(campaign.Id)).RowVersion), null));

        Assert.Equal("EML_CAMPAIGN_CHANGED_AFTER_APPROVAL", result.Error.Code);
        Assert.Equal("Approved", (await Get(campaign.Id)).Status);
        Assert.Empty(await Messages(campaign.Id));
    }

    public void Dispose() => _app.Dispose();
}
