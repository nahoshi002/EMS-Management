using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Security.Application.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Customers;

/// <summary>
/// Chăm sóc khách hàng (chốt 2026-11-14): đồng ý nhận tin theo kênh (tin chăm sóc chỉ gửi người đã đồng ý, giữ lịch sử ghi nhận), SMS / Zalo OA qua hàng đợi
/// EML (chuẩn hóa số, thử lại khi lỗi tạm thời, Failed khi hết lượt).
/// </summary>
public sealed class CareChannelTests : IDisposable
{
    private readonly TestApp _app = new();

    private async Task<(Guid Customer, Guid Agreed, Guid NotAsked)> SeedAsync()
    {
        var owner = (await _app.Send(new CreateEmployeeCommand("CS01", "Nhân viên CSKH", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateUserCommand("cs01", "Employee", owner, null));
        var customer = (await _app.Send(new CreateCustomerCommand(null, new NewPartnerRequest("KH01", "Nguyễn Văn Khách", "Individual", null, null), owner, null,
            false))).Value.Customer.Id;
        await _app.ApproveAsync("Customer", customer);
        var agreed = (await _app.Send(new CreateContactCommand(customer, "Nguyễn Văn Khách", "khach@a.example", "0912 345 678", false))).Value.Id;
        var notAsked = (await _app.Send(new CreateContactCommand(customer, "Người nhà", null, "0987654000", false))).Value.Id;
        return (customer, agreed, notAsked);
    }

    [Fact]
    public async Task Care_messages_go_only_to_consented_contacts_and_are_dispatched_with_retries()
    {
        var (customer, agreed, notAsked) = await SeedAsync();
        var care = await _app.Send(new RecordConsentCommand(agreed, "Sms", true, "Phiếu đăng ký tại quầy"));
        Assert.True(care.IsSuccess, care.IsFailure ? care.Error.Code : null);
        await _app.Send(new RecordConsentCommand(agreed, "Zalo", true, "Quan tâm OA"));
        await _app.Send(new RecordConsentCommand(agreed, "Zalo", false, "Khách gọi yêu cầu ngừng"));
        var view = (await _app.Send(new GetContactCareQuery(agreed))).Value;
        Assert.Equal("Revoked", view.Current.Single(c => c.Channel == "Zalo").Status); // bản mới nhất thay bản cũ
        Assert.Equal(3, view.History.Count);                                          // giữ lịch sử
        await _app.Send(new SaveContactDetailCommand(agreed, new DateOnly(1980, 11, 20), "1234567890"));
        await _app.Send(new RecordConsentCommand(notAsked, "Sms", true, "Đồng ý qua điện thoại"));

        var sms = await _app.Send(new SendCareMessageCommand(customer, "Sms", [agreed, notAsked], "Chào {{Contact_Name}}, {{Customer_Name}} kính chúc sức khỏe."));
        Assert.True(sms.IsSuccess, sms.IsFailure ? sms.Error.Code : null);
        Assert.All(sms.Value, r => Assert.Equal("Queued", r.Outcome));
        // Chưa từng được hỏi = chưa đồng ý (không gửi).
        var stranger = (await _app.Send(new CreateContactCommand(customer, "Chưa hỏi", null, "0911111111", false))).Value.Id;
        Assert.Equal("No_Consent", Assert.Single((await _app.Send(new SendCareMessageCommand(customer, "Sms", [stranger], "x"))).Value).Outcome);
        var zalo = (await _app.Send(new SendCareMessageCommand(customer, "Zalo", [agreed], "Tin Zalo"))).Value;
        Assert.Equal("No_Consent", Assert.Single(zalo).Outcome); // đã từ chối Zalo

        var queued = await Messages();
        Assert.Contains(queued, m => m.Address == "84912345678" && m.Body == "Chào Nguyễn Văn Khách, Nguyễn Văn Khách kính chúc sức khỏe.");

        // Worker: số kết thúc 000 bị nhà cung cấp giả lập từ chối tạm thời → thử lại sau, hết 3 lượt thì Failed.
        await Dispatch();
        var after = await Messages();
        Assert.Equal(ChannelMessageStatus.Sent, after.Single(m => m.Address == "84912345678").Status);
        var failing = after.Single(m => m.Address == "84987654000");
        Assert.Equal((ChannelMessageStatus.Queued, 1), (failing.Status, failing.AttemptCount));
        for (var i = 0; i < 3; i++)
        {
            _app.Clock.Now = _app.Clock.Now.AddMinutes(31);
            await Dispatch();
        }
        Assert.Equal(ChannelMessageStatus.Failed, (await Messages()).Single(m => m.Address == "84987654000").Status);
        var listed = (await _app.Send(new ListCustomerMessagesQuery(customer))).Value;
        Assert.Equal(2, listed.Count);
        Assert.Contains(listed, m => m.ContactName == "Người nhà" && m.LastError == "Nhà cung cấp tạm lỗi");
    }

    [Fact]
    public void Phone_numbers_are_normalized_and_invalid_ones_rejected()
    {
        Assert.Equal("84912345678", ChannelMessageSender.Normalize(ChannelMessageChannel.Sms, "0912.345.678"));
        Assert.Equal("84912345678", ChannelMessageSender.Normalize(ChannelMessageChannel.Sms, "+84 912 345 678"));
        Assert.Null(ChannelMessageSender.Normalize(ChannelMessageChannel.Sms, "12345"));
        Assert.Null(ChannelMessageSender.Normalize(ChannelMessageChannel.Zalo, "abc"));
    }

    private Task<List<ChannelMessage>> Messages() => _app.WithScope(sp =>
        sp.GetRequiredService<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>().ChannelMessages.ToListAsync());

    private Task<int> Dispatch() => _app.WithScope(sp => sp.GetRequiredService<ChannelDispatcher>().RunAsync(50, default));

    /// <summary>Sửa lỗi 2026-11-29: dừng giữa lô (Worker tắt) – tin đã gửi phải được lưu là Sent, không còn Queued để bị gửi lại.</summary>
    [Fact]
    public async Task Stopping_mid_batch_keeps_already_sent_messages_as_sent()
    {
        var (customer, agreed, notAsked) = await SeedAsync();
        await _app.Send(new RecordConsentCommand(agreed, "Sms", true, "Đồng ý"));
        await _app.Send(new RecordConsentCommand(notAsked, "Sms", true, "Đồng ý"));
        Assert.True((await _app.Send(new SendCareMessageCommand(customer, "Sms", [agreed, notAsked], "Tin thử"))).IsSuccess);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _app.WithScope(sp =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ChannelOptions>>();
            var provider = new StopAfterFirst(options.Value.For(ChannelMessageChannel.Sms).Mode);
            return new ChannelDispatcher(sp.GetRequiredService<Ems.Modules.Communication.Application.ICommunicationDbContext>(), [provider], options,
                _app.Clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<ChannelDispatcher>.Instance).RunAsync(50, default);
        }));

        var after = await Messages();
        Assert.Equal(1, after.Count(m => m.Status == ChannelMessageStatus.Sent));
        Assert.Equal(1, after.Count(m => m.Status == ChannelMessageStatus.Queued));
    }

    private sealed class StopAfterFirst(string mode) : IChannelProvider
    {
        private int _calls;

        public ChannelMessageChannel Channel => ChannelMessageChannel.Sms;

        public string Mode => mode;

        public Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken) =>
            ++_calls == 1 ? Task.FromResult(new ChannelSendResult(true, "p-1", null)) : throw new OperationCanceledException("Worker dừng");
    }

    public void Dispose() => _app.Dispose();
}
