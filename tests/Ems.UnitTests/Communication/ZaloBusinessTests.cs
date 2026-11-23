using System.Text.Json;
using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Communication.Infrastructure.Persistence;
using Ems.Modules.Communication.Infrastructure.Sending;
using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Security.Application.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Communication;

/// <summary>
/// Zalo – mẫu ZBS, người quan tâm OA (tài liệu Zalo đối chiếu 2026-11-23; quyết định chủ dự án 2026-11-23): nhân viên chọn kênh "Zalo mẫu" hoặc tin Tư vấn tự
/// chuyển sang mẫu dự phòng khi người nhận không tương tác 7 ngày; đồng ý dùng chung kênh Zalo; người dùng chia sẻ số điện thoại → tự gắn người liên hệ trùng
/// số, còn lại gắn tay.
/// </summary>
public sealed class ZaloBusinessTests : IDisposable
{
    private const string Reminder = """
        {"templateId":"111","templateName":"Nhắc lịch tái khám","status":"ENABLE","templateTag":"CUSTOMER_CARE","price_sdt":"300","previewUrl":"https://zalo.test/p",
         "listParams":[{"name":"customer_name","require":true,"type":"STRING","maxLength":10},{"name":"note","require":false,"type":"STRING","maxLength":50}]}
        """;

    private const string Rejected = """{"templateId":"222","templateName":"Bị từ chối","status":"REJECT","listParams":[{"name":"a","require":true,"maxLength":30}]}""";

    private readonly ZaloOaTests.FakeZalo _zalo = new();
    private readonly TestApp _app;

    public ZaloBusinessTests()
    {
        _zalo.Templates["111"] = Reminder;
        _zalo.Templates["222"] = Rejected;
        _app = new TestApp(configure: services =>
        {
            services.Configure<ChannelOptions>(o =>
            {
                o.Zalo.Mode = "Http";
                o.Zalo.AppId = "1234567890";
                o.Zalo.SecretKey = "app-secret";
                o.Zalo.InfoRequestImageUrl = "https://ems.test/zalo.png";
            });
            services.AddSingleton<IHttpClientFactory>(_zalo);
            services.AddScoped<IChannelProvider, ZaloOaProvider>();
            services.AddScoped<IChannelProvider, ZaloTemplateProvider>();
        });
    }

    private async Task<ZaloTemplateViewDto> ConnectAndSyncAsync(bool fallback = false)
    {
        Assert.True((await _app.Send(new ConnectZaloOaCommand("RT0", "OA1"))).IsSuccess);
        var synced = await _app.Send(new SyncZaloTemplatesCommand());
        Assert.True(synced.IsSuccess, synced.IsFailure ? synced.Error.Message : null);
        var reminder = synced.Value.Single(t => t.ZaloId == "111");
        var configured = await _app.Send(new ConfigureZaloTemplateCommand(reminder.Id, Convert.FromBase64String(reminder.RowVersion),
            new Dictionary<string, string> { ["customer_name"] = "{{Contact_Name}}", ["note"] = "{{Message}}" }, fallback));
        Assert.True(configured.IsSuccess, configured.IsFailure ? configured.Error.Message : null);
        return configured.Value;
    }

    [Fact]
    public async Task Templates_sync_from_zalo_keep_mappings_and_only_usable_templates_can_be_fallback()
    {
        var reminder = await ConnectAndSyncAsync();
        Assert.Equal(("Nhắc lịch tái khám", "CUSTOMER_CARE", 300m, true), (reminder.Name, reminder.Tag, reminder.Price!.Value, reminder.Usable));
        Assert.Equal(["customer_name", "note"], reminder.Params.Select(p => p.Name));
        Assert.True(reminder.Params[0].Required);

        var rejected = (await _app.Send(new ListZaloTemplatesQuery())).Value.Single(t => t.ZaloId == "222");
        Assert.False(rejected.Usable); // Zalo chưa duyệt (REJECT)
        var asFallback = await _app.Send(new ConfigureZaloTemplateCommand(rejected.Id, Convert.FromBase64String(rejected.RowVersion),
            new Dictionary<string, string> { ["a"] = "x" }, true));
        Assert.Equal("EML_ZALO_TEMPLATE_NOT_USABLE", asFallback.Error.Code);
        var unknown = await _app.Send(new ConfigureZaloTemplateCommand(reminder.Id, Convert.FromBase64String(reminder.RowVersion),
            new Dictionary<string, string> { ["khong_co"] = "x" }, false));
        Assert.True(unknown.IsFailure);

        _zalo.Templates.Remove("222");
        var again = (await _app.Send(new SyncZaloTemplatesCommand())).Value;
        Assert.Equal("Removed", again.Single(t => t.ZaloId == "222").Status);
        Assert.Equal("{{Contact_Name}}", again.Single(t => t.ZaloId == "111").Mapping["customer_name"]); // đồng bộ lại không ghi đè cách điền
    }

    [Fact]
    public async Task Template_message_is_sent_by_phone_with_rendered_parameters_truncated_to_zalo_limits()
    {
        var reminder = await ConnectAndSyncAsync();
        var queued = await Queue(new ChannelMessageRequest("Zalo_Template", "0912 345 678", "Mai 8 giờ tái khám", null, "Test", null, reminder.Id,
            new Dictionary<string, string> { ["Contact_Name"] = "Nguyễn Văn Khách Hàng" }));
        Assert.True(queued.IsSuccess, queued.IsFailure ? queued.Error.Message : null);
        await Dispatch();

        var (token, body) = Assert.Single(_zalo.TemplateSends);
        Assert.Equal("AT1", token);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("84912345678", json.RootElement.GetProperty("phone").GetString());
        Assert.Equal("111", json.RootElement.GetProperty("template_id").GetString());
        Assert.Equal("Nguyễn Văn", json.RootElement.GetProperty("template_data").GetProperty("customer_name").GetString()); // tối đa 10 ký tự
        Assert.Equal("Mai 8 giờ tái khám", json.RootElement.GetProperty("template_data").GetProperty("note").GetString());
        Assert.Equal(queued.Value.ToString("N"), json.RootElement.GetProperty("tracking_id").GetString());
        var sent = (await Messages()).Single();
        Assert.Equal((ChannelMessageStatus.Sent, "zbs-1"), (sent.Status, sent.ProviderMessageId));

        var rejected = (await _app.Send(new ListZaloTemplatesQuery())).Value.Single(t => t.ZaloId == "222");
        Assert.Equal("EML_ZALO_TEMPLATE_NOT_USABLE", (await Queue(new ChannelMessageRequest("Zalo_Template", "0912345678", "x", null, "Test", null, rejected.Id))).Error.Code);
        Assert.True((await Queue(new ChannelMessageRequest("Zalo_Template", "0912345678", "x", null, "Test", null))).IsFailure); // thiếu mẫu
    }

    [Fact]
    public async Task Consult_message_rejected_for_no_interaction_switches_to_the_fallback_template_only_when_one_is_set()
    {
        var reminder = await ConnectAndSyncAsync(fallback: true);
        _zalo.SendReplies.Enqueue("""{"error":-230,"message":"User has not interacted with the OA in the past 7 days"}""");
        var original = (await Queue(new ChannelMessageRequest("Zalo", "123456789012", "Nhắc lịch", null, "Test", null, null,
            new Dictionary<string, string> { ["Contact_Name"] = "An" }, "0912345678"))).Value;
        await Dispatch();

        var messages = await Messages();
        var failed = messages.Single(m => m.Id == original);
        Assert.Equal(ChannelMessageStatus.Failed, failed.Status);
        Assert.Contains("đã chuyển sang tin mẫu ZBS", failed.LastError);
        var copy = messages.Single(m => m.FallbackOfId == original);
        Assert.Equal((ChannelMessageChannel.Zalo_Template, "84912345678", reminder.Id), (copy.Channel, copy.Address, copy.ZaloTemplateId!.Value));
        await Dispatch();
        Assert.Equal(ChannelMessageStatus.Sent, (await Messages()).Single(m => m.Id == copy.Id).Status);
        Assert.Contains("\"customer_name\":\"An\"", Assert.Single(_zalo.TemplateSends).Body);

        // Bỏ mẫu dự phòng → tin Tư vấn lỗi -230 chỉ thất bại, không phát sinh tin mẫu (tính phí).
        var current = (await _app.Send(new ListZaloTemplatesQuery())).Value.Single(t => t.ZaloId == "111");
        await _app.Send(new ConfigureZaloTemplateCommand(current.Id, Convert.FromBase64String(current.RowVersion), current.Mapping, false));
        _zalo.SendReplies.Enqueue("""{"error":-230,"message":"no interaction"}""");
        var second = (await Queue(new ChannelMessageRequest("Zalo", "123456789012", "Lần 2", null, "Test", null, null, null, "0912345678"))).Value;
        await Dispatch();
        var after = await Messages();
        Assert.Equal(ChannelMessageStatus.Failed, after.Single(m => m.Id == second).Status);
        Assert.DoesNotContain(after, m => m.FallbackOfId == second);
    }

    [Fact]
    public async Task Template_send_with_invalid_token_refreshes_and_retries_once()
    {
        var reminder = await ConnectAndSyncAsync();
        _zalo.TemplateReplies.Enqueue("""{"error":-124,"message":"Access token invalid"}""");
        await Queue(new ChannelMessageRequest("Zalo_Template", "0912345678", "x", null, "Test", null, reminder.Id,
            new Dictionary<string, string> { ["Contact_Name"] = "An" }));
        await Dispatch();
        Assert.Equal(["AT1", "AT2"], _zalo.TemplateSends.Select(s => s.AccessToken));
        Assert.Equal(ChannelMessageStatus.Sent, (await Messages()).Single().Status);
    }

    [Fact]
    public async Task Webhook_events_track_followers_and_shared_phone_links_the_matching_contact()
    {
        var (_, contact, other) = await SeedCustomerAsync();
        await Webhook("""{"oa_id":"OA1","follower":{"id":"5550001"},"event_name":"follow","source":"oa_profile","app_id":"1234567890","timestamp":"1763860000000"}""");
        await Webhook("""{"app_id":"1234567890","sender":{"id":"5550001"},"recipient":{"id":"OA1"},"event_name":"user_send_text","message":{"text":"Xin chào","msg_id":"m1"},"timestamp":"1763860100000"}""");
        var listed = Assert.Single((await _app.Send(new ListZaloFollowersQuery(null))).Value);
        Assert.Equal(("Following", "oa_profile", DateTimeOffset.FromUnixTimeMilliseconds(1763860100000)), (listed.Status, listed.Source!, listed.LastInteractionAt!.Value));
        Assert.Null(listed.ContactId);

        await Webhook("""{"sender":{"id":"5550001"},"recipient":{"id":"OA1"},"event_name":"user_submit_info","app_id":"1234567890","timestamp":"1763860200000","info":{"name":"Nguyễn Văn Khách","phone":"84912345678"}}""");
        Assert.Equal(1, await _app.RunZaloUserInfoOutboxAsync());
        var linked = Assert.Single((await _app.Send(new ListZaloFollowersQuery("849123"))).Value); // tìm theo số đã chia sẻ
        Assert.Equal((contact, "Nguyễn Văn Khách", "84912345678"), (linked.ContactId!.Value, linked.ContactName!, linked.SharedPhone!));
        Assert.Equal("5550001", (await _app.Send(new GetContactCareQuery(contact))).Value.ZaloUserId);

        // Gắn tay: user đã gắn người khác → 409; bỏ gắn rồi gắn lại được.
        Assert.Equal("CRM_ZALO_USER_LINKED", (await _app.Send(new LinkZaloFollowerCommand("5550001", other))).Error.Code);
        Assert.Null((await _app.Send(new LinkZaloFollowerCommand("5550001", null))).Value.ContactId);
        Assert.Equal(other, (await _app.Send(new LinkZaloFollowerCommand("5550001", other))).Value.ContactId);

        await Webhook("""{"oa_id":"OA1","follower":{"id":"5550001"},"event_name":"unfollow","app_id":"1234567890","timestamp":"1763860300000"}""");
        Assert.Equal("Unfollowed", Assert.Single((await _app.Send(new ListZaloFollowersQuery(null))).Value).Status);
        Assert.Equal("ignored", await Webhook("""{"event_name":"oa_send_text","sender":{"id":"OA1"},"app_id":"1234567890","timestamp":"1"}"""));
    }

    [Fact]
    public async Task Shared_phone_matching_several_contacts_is_left_for_manual_linking()
    {
        var (customer, contact, _) = await SeedCustomerAsync();
        await _app.Send(new CreateContactCommand(customer, "Trùng số", null, "+84 912 345 678", false));
        await Webhook("""{"sender":{"id":"5550009"},"recipient":{"id":"OA1"},"event_name":"user_submit_info","app_id":"1234567890","timestamp":"1763860200000","info":{"phone":"0912345678"}}""");
        await _app.RunZaloUserInfoOutboxAsync();
        Assert.Null(Assert.Single((await _app.Send(new ListZaloFollowersQuery(null))).Value).ContactId);
        Assert.Null((await _app.Send(new GetContactCareQuery(contact))).Value.ZaloUserId);
    }

    [Fact]
    public async Task Staff_can_send_the_info_request_template_to_a_follower()
    {
        Assert.True((await _app.Send(new ConnectZaloOaCommand("RT0", "OA1"))).IsSuccess);
        await Webhook("""{"oa_id":"OA1","follower":{"id":"5550001"},"event_name":"follow","source":"oa_profile","app_id":"1234567890","timestamp":"1763860000000"}""");
        var sent = await _app.Send(new RequestZaloUserInfoCommand("5550001"));
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Message : null);
        var request = Assert.Single(_zalo.Sends).Body;
        Assert.Contains("\"template_type\":\"request_user_info\"", request);
        Assert.Contains("https://ems.test/zalo.png", request);
        Assert.Equal(CommonNotFound, (await _app.Send(new RequestZaloUserInfoCommand("999"))).Error.Code);
    }

    private static readonly string CommonNotFound = Ems.BuildingBlocks.Application.Errors.CommonErrors.NotFound("Zalo_Follower").Code;

    private static readonly string CareErrorsZaloTemplateRequired = Ems.Modules.Customers.Domain.CareErrors.ZaloTemplateRequired.Message;

    [Fact]
    public async Task Care_messages_can_use_a_zbs_template_under_the_zalo_consent()
    {
        var reminder = await ConnectAndSyncAsync();
        var (customer, contact, _) = await SeedCustomerAsync();
        var noConsent = await _app.Send(new SendCareMessageCommand(customer, "Zalo_Template", [contact], "", reminder.Id));
        Assert.Equal("No_Consent", Assert.Single(noConsent.Value).Outcome);
        await _app.Send(new RecordConsentCommand(contact, "Zalo", true, "Phiếu đăng ký"));
        var sent = await _app.Send(new SendCareMessageCommand(customer, "Zalo_Template", [contact], "Mai tái khám", reminder.Id));
        Assert.Equal("Queued", Assert.Single(sent.Value).Outcome);
        Assert.True((await _app.Send(new SendCareMessageCommand(customer, "Zalo_Template", [contact], "x"))).IsFailure); // thiếu mẫu
        var message = (await Messages()).Single();
        Assert.Equal((ChannelMessageChannel.Zalo_Template, "84912345678", reminder.Id), (message.Channel, message.Address, message.ZaloTemplateId!.Value));
        Assert.Contains("\"Contact_Name\":\"Nguy", message.Variables);

        // Tin Tư vấn Zalo mang theo số điện thoại để chuyển mẫu dự phòng.
        await _app.Send(new SaveContactDetailCommand(contact, null, "123456789012"));
        await _app.Send(new SendCareMessageCommand(customer, "Zalo", [contact], "Chào {{Contact_Name}}"));
        var consult = (await Messages()).Single(m => m.Channel == ChannelMessageChannel.Zalo);
        Assert.Equal(("123456789012", "84912345678"), (consult.Address, consult.FallbackAddress!));

        // Chương trình chăm sóc kênh Zalo mẫu: bắt buộc mẫu dùng được.
        Assert.Equal(CareErrorsZaloTemplateRequired, (await SaveProgram(null)).Error.Message);
        var rejected = (await _app.Send(new ListZaloTemplatesQuery())).Value.Single(t => t.ZaloId == "222");
        Assert.Equal("CRM_ZALO_TEMPLATE_NOT_USABLE", (await SaveProgram(rejected.Id)).Error.Code);
        var program = await SaveProgram(reminder.Id);
        Assert.True(program.IsSuccess, program.IsFailure ? program.Error.Message : null);
        Assert.Equal(reminder.Id, program.Value.ZaloTemplateId);
    }

    private Task<Ems.SharedKernel.Results.Result<CareProgramDto>> SaveProgram(Guid? templateId) =>
        _app.Send(new SaveCareProgramCommand(null, null, $"ZBS{Guid.NewGuid():N}"[..20], "Sinh nhật ZBS", "Birthday", null, "Zalo_Template", null,
            "Chúc mừng sinh nhật {{Contact_Name}}", 0, null, templateId));

    [Fact]
    public void Webhook_signature_follows_the_documented_formula()
    {
        const string body = """{"app_id":"1234567890","event_name":"follow","timestamp":"1763860000000"}""";
        var mac = ZaloWebhookSignature.Compute("1234567890", body, "1763860000000", "oa-secret");
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("1234567890" + body + "1763860000000" + "oa-secret"))), mac);
        Assert.True(ZaloWebhookSignature.Verify($"mac={mac}", "1234567890", body, "1763860000000", "oa-secret"));
        Assert.True(ZaloWebhookSignature.Verify($"mac = {mac.ToUpperInvariant()}", "1234567890", body, "1763860000000", "oa-secret"));
        Assert.False(ZaloWebhookSignature.Verify($"mac={mac}", "1234567890", body + " ", "1763860000000", "oa-secret"));
        Assert.False(ZaloWebhookSignature.Verify(null, "1234567890", body, "1763860000000", "oa-secret"));
    }

    private async Task<(Guid Customer, Guid Contact, Guid Other)> SeedCustomerAsync()
    {
        var owner = (await _app.Send(new CreateEmployeeCommand("CS01", "Nhân viên CSKH", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateUserCommand("cs01", "Employee", owner, null));
        var customer = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest("KH01", "Nguyễn Văn Khách", "Individual", null, null), owner, null,
            false))).Value.Customer.Id;
        await _app.ApproveAsync("Customer", customer);
        var contact = (await _app.Send(new CreateContactCommand(customer, "Nguyễn Văn Khách", "khach@a.example", "0912 345 678", false))).Value.Id;
        var other = (await _app.Send(new CreateContactCommand(customer, "Người nhà", null, "0987654321", false))).Value.Id;
        return (customer, contact, other);
    }

    private Task<string> Webhook(string json) =>
        _app.WithScope(sp => sp.GetRequiredService<ZaloWebhookProcessor>().HandleAsync(JsonDocument.Parse(json).RootElement, default));

    private Task<Ems.SharedKernel.Results.Result<Guid>> Queue(ChannelMessageRequest request) =>
        _app.WithScope(sp => sp.GetRequiredService<IChannelMessageSender>().QueueAsync(request));

    private Task<int> Dispatch() => _app.WithScope(sp => sp.GetRequiredService<ChannelDispatcher>().RunAsync(50, default));

    private Task<List<ChannelMessage>> Messages() =>
        _app.WithScope(sp => sp.GetRequiredService<CommunicationDbContext>().ChannelMessages.AsNoTracking().ToListAsync());

    public void Dispose() => _app.Dispose();
}
