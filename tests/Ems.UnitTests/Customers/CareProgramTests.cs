using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Customers.Infrastructure.Persistence;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Security.Application.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Customers;

/// <summary>
/// Chương trình chăm sóc tự động + nhóm động (chốt 2026-11-14): sinh nhật (trước N ngày), hỏi thăm sau khi đóng hồ sơ, tạo việc chăm sóc; chỉ gửi người đã
/// đồng ý; khóa lần chạy chống gửi trùng; nội dung duyệt qua SYS trước khi chạy. Đồng hồ thử: 10/11/2026.
/// </summary>
public sealed class CareProgramTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _customer, _agreed, _other;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        var owner = (await _app.Send(new CreateEmployeeCommand("CS01", "CSKH", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateUserCommand("cs01", "Employee", owner, null));
        _customer = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest("KH01", "Nguyễn Văn Khách", "Individual", null, null), owner, "VIP",
            false))).Value.Customer.Id;
        await _app.ApproveAsync("Customer", _customer);
        _agreed = (await _app.Send(new CreateContactCommand(_customer, "Nguyễn Văn Khách", "khach@a.example", "0912345678", false))).Value.Id;
        _other = (await _app.Send(new CreateContactCommand(_customer, "Người nhà", null, "0987654321", false))).Value.Id;
        await _app.Send(new RecordConsentCommand(_agreed, "Sms", true, "Phiếu đăng ký"));
        await _app.Send(new SaveContactDetailCommand(_agreed, new DateOnly(1980, 11, 13), null));
        await _app.Send(new SaveContactDetailCommand(_other, new DateOnly(1990, 11, 13), null));
    }

    private async Task<CareProgramDto> ActiveProgramAsync(string code, string trigger, string channel, int offset, string? subject = null)
    {
        var created = await _app.Send(new SaveCareProgramCommand(null, null, code, code, trigger, null, channel, subject, "Chúc {{Contact_Name}} sinh nhật vui vẻ!", offset, null));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        // Chưa có quy trình duyệt: trình không được, về nháp. Giả lập SYS duyệt.
        Assert.True((await _app.Send(new SubmitCareProgramCommand(created.Value.Id))).IsFailure);
        await Crm(async db => { (await db.CarePrograms.SingleAsync(p => p.Id == created.Value.Id)).Submit(); return await db.SaveChangesAsync(); });
        await _app.ApproveAsync("Care_Program", created.Value.Id);
        return (await _app.Send(new ListCareProgramsQuery())).Value.Single(p => p.Id == created.Value.Id);
    }

    [Fact]
    public async Task Birthday_program_sends_only_to_consented_contacts_once_and_care_task_channel_creates_tasks()
    {
        await SeedAsync();
        var sms = await ActiveProgramAsync("SN-SMS", "Birthday", "Sms", 3); // 10/11 + 3 = 13/11
        Assert.Equal("Active", sms.Status);
        var task = await ActiveProgramAsync("SN-GOI", "Birthday", "Care_Task", 3, "Gọi chúc mừng {{Contact_Name}}");

        Assert.Equal(4, await Engine(e => e.RunAsync(default)));
        var runs = await Crm(db => db.CareProgramRuns.ToListAsync());
        Assert.Equal(CareProgramRunOutcome.Sent, runs.Single(r => r.CareProgramId == sms.Id && r.ContactId == _agreed).Outcome);
        Assert.Equal(CareProgramRunOutcome.No_Consent, runs.Single(r => r.CareProgramId == sms.Id && r.ContactId == _other).Outcome);
        Assert.All(runs.Where(r => r.CareProgramId == task.Id), r => Assert.Equal(CareProgramRunOutcome.Task_Created, r.Outcome));
        Assert.Contains(await Crm(db => db.CustomerCareTasks.ToListAsync()), t => t.Title == "Gọi chúc mừng Người nhà");
        Assert.Equal("Chúc Nguyễn Văn Khách sinh nhật vui vẻ!", Assert.Single(await _app.WithScope(sp =>
            sp.GetRequiredService<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>().ChannelMessages.ToListAsync())).Body);

        // Worker chạy lại cùng ngày: không tạo/gửi trùng.
        Assert.Equal(0, await Engine(e => e.RunAsync(default)));
        Assert.Equal(4, await Crm(db => db.CareProgramRuns.CountAsync()));

        // Sửa nội dung → về nháp, không chạy cho tới khi duyệt lại.
        var edited = await _app.Send(new SaveCareProgramCommand(sms.Id, V(sms.RowVersion), sms.Code, sms.Name, "Birthday", null, "Sms", null, "Nội dung mới", 3, null));
        Assert.Equal("Draft", edited.Value.Status);
    }

    [Fact]
    public async Task Case_closed_followup_is_scheduled_and_runs_after_offset_and_segments_preview_members()
    {
        await SeedAsync();
        var followup = await ActiveProgramAsync("HOI-THAM", "Case_Closed", "Sms", 2);
        await Engine(async e => { await e.CaseClosedAsync(_customer, Guid.NewGuid(), default); return 0; });
        var scheduled = await Crm(db => db.CareProgramRuns.Where(r => r.CareProgramId == followup.Id).ToListAsync());
        Assert.Equal(2, scheduled.Count);
        Assert.All(scheduled, r => Assert.Equal((CareProgramRunOutcome.Scheduled, new DateOnly(2026, 11, 12)), (r.Outcome, r.DueOn)));
        Assert.Equal(0, await Engine(e => e.RunAsync(default))); // chưa tới ngày
        _app.Clock.Now = _app.Clock.Now.AddDays(2);
        Assert.Equal(2, await Engine(e => e.RunAsync(default)));
        Assert.Contains(await Crm(db => db.CareProgramRuns.ToListAsync()), r => r.ContactId == _agreed && r.Outcome == CareProgramRunOutcome.Sent);

        // Nhóm động: nhóm VIP chưa tương tác 30 ngày, sinh nhật trong tháng.
        var rule = await _app.Send(new SaveSegmentRuleCommand(null, null, "VIP-SN", "VIP sinh nhật tháng này", "VIP", 30, true, null, true));
        Assert.True(rule.IsSuccess, rule.IsFailure ? rule.Error.Code : null);
        var members = (await _app.Send(new PreviewSegmentQuery(rule.Value.Rule.Id))).Value;
        Assert.Equal(2, members.Count);
        Assert.All(members, m => Assert.Equal("Nguyễn Văn Khách", m.CustomerName));
        Assert.True((await _app.Send(new SaveSegmentRuleCommand(null, null, "RONG", "Rỗng", null, null, null, null, true))).IsFailure); // cần điều kiện
    }

    [Fact]
    public async Task Program_attached_to_segment_only_reaches_current_members()
    {
        await SeedAsync();
        var other = (await _app.Send(new SaveSegmentRuleCommand(null, null, "THUONG", "Khách thường", "Thuong", null, null, null, true))).Value.Rule.Id;
        var vip = (await _app.Send(new SaveSegmentRuleCommand(null, null, "VIP", "Khách VIP", "VIP", null, null, null, true))).Value.Rule.Id;
        var created = await _app.Send(new SaveCareProgramCommand(null, null, "SN-THUONG", "SN thường", "Birthday", other, "Sms", null, "Chúc mừng", 3, null));
        var forVip = await _app.Send(new SaveCareProgramCommand(null, null, "SN-VIP", "SN VIP", "Birthday", vip, "Sms", null, "Chúc mừng", 3, null));
        foreach (var id in new[] { created.Value.Id, forVip.Value.Id })
        {
            await Crm(async db => { (await db.CarePrograms.SingleAsync(p => p.Id == id)).Submit(); return await db.SaveChangesAsync(); });
            await _app.ApproveAsync("Care_Program", id);
        }

        await Engine(e => e.RunAsync(default));
        var runs = await Crm(db => db.CareProgramRuns.ToListAsync());
        Assert.DoesNotContain(runs, r => r.CareProgramId == created.Value.Id); // khách VIP không thuộc nhóm "Thuong"
        Assert.Equal(2, runs.Count(r => r.CareProgramId == forVip.Value.Id));
    }

    [Fact]
    public async Task Survey_link_is_unique_per_recipient_answered_once_and_reported()
    {
        await SeedAsync();
        var created = await _app.Send(new SaveCareProgramCommand(null, null, "KS", "Khảo sát sau khiếu nại", "Case_Closed", null, "Sms", null,
            "Mời {{Contact_Name}} đánh giá: {{Survey_Link}}", 0, null));
        await Crm(async db => { (await db.CarePrograms.SingleAsync(p => p.Id == created.Value.Id)).Submit(); return await db.SaveChangesAsync(); });
        await _app.ApproveAsync("Care_Program", created.Value.Id);
        await Engine(async e => { await e.CaseClosedAsync(_customer, Guid.NewGuid(), default); return 0; });
        await Engine(e => e.RunAsync(default));

        // Chỉ người đã đồng ý SMS nhận tin → một lời mời; mã gốc chỉ có trong tin, CSDL lưu băm.
        var invitation = Assert.Single(await Crm(db => db.SurveyInvitations.ToListAsync()));
        var body = Assert.Single(await _app.WithScope(sp =>
            sp.GetRequiredService<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>().ChannelMessages.ToListAsync())).Body;
        Assert.StartsWith("Mời Nguyễn Văn Khách đánh giá: https://ems.test/survey/", body);
        var token = body[(body.LastIndexOf('/') + 1)..];
        Assert.Equal(SurveyLinks.Hash(token), invitation.TokenHash);
        Assert.DoesNotContain(token, invitation.TokenHash);

        await _app.WithScope(async sp =>
        {
            var responder = sp.GetRequiredService<SurveyResponder>();
            Assert.Null(await responder.IdentifyAsync("ma-sai", default));
            var id = (await responder.IdentifyAsync(token, default))!.Value.Id;
            var page = await responder.GetAsync(id, default);
            Assert.Equal(("Open", "Nguyễn Văn Khách", "Nguyễn Văn Khách"), (page.State, page.ContactName, page.OrganisationName));
            Assert.Equal("VALIDATION_FAILED", (await responder.AnswerAsync(id, new AnswerSurveyRequest(6, null), default)).Error.Code);
            var answered = await responder.AnswerAsync(id, new AnswerSurveyRequest(4, "Nhân viên nhiệt tình"), default);
            Assert.Equal(("Answered", 4), (answered.Value.State, answered.Value.Score));
            Assert.Equal("CRM_SURVEY_ANSWERED", (await responder.AnswerAsync(id, new AnswerSurveyRequest(5, null), default)).Error.Code);
            return 0;
        });
        var interaction = await Crm(db => db.Interactions.SingleAsync(i => i.Type == InteractionType.Survey));
        Assert.Equal((_agreed, "Khảo sát hài lòng: 4/5. Góp ý: Nhân viên nhiệt tình"), (interaction.ContactId!.Value, interaction.Result));

        var today = DateOnly.FromDateTime(_app.Clock.Now.UtcDateTime);
        var report = (await _app.Send(new Ems.Modules.Customers.Application.Reports.GetCustomerReportQuery(today.AddDays(-1), today, null, null))).Value;
        Assert.Equal((1, 1, 4m), (report.Surveys.Invited, report.Surveys.Answered, report.Surveys.AverageScore));
        var row = Assert.Single((await _app.Send(new ListSurveyResponsesQuery(today.AddDays(-1), today))).Value);
        Assert.Equal(("Answered", "Khảo sát sau khiếu nại", "Nhân viên nhiệt tình"), (row.Status, row.ProgramName, row.Comment));

        // Hết hạn (mặc định 14 ngày): lời mời mới không trả lời được nữa.
        var (expiring, url) = await _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<SurveyLinks>().Create(invitation.CompanyId, _customer, _other, null)));
        await Crm(db => { db.SurveyInvitations.Add(expiring); return db.SaveChangesAsync(); });
        _app.Clock.Now = _app.Clock.Now.AddDays(15);
        await _app.WithScope(async sp =>
        {
            var responder = sp.GetRequiredService<SurveyResponder>();
            var id = (await responder.IdentifyAsync(url[(url.LastIndexOf('/') + 1)..], default))!.Value.Id;
            Assert.Equal("Expired", (await responder.GetAsync(id, default)).State);
            Assert.Equal("CRM_SURVEY_EXPIRED", (await responder.AnswerAsync(id, new AnswerSurveyRequest(5, null), default)).Error.Code);
            return 0;
        });
    }

    private Task<T> Crm<T>(Func<CustomersDbContext, Task<T>> action) => _app.WithScope(sp => action(sp.GetRequiredService<CustomersDbContext>()));

    private Task<int> Engine(Func<CareProgramEngine, Task<int>> action) => _app.WithScope(sp => action(sp.GetRequiredService<CareProgramEngine>()));

    public void Dispose() => _app.Dispose();
}
