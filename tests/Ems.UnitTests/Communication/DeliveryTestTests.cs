using Ems.Modules.Communication.Application.Channels;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Communication;

/// <summary>Gửi thử cấu hình Email/SMS/Zalo từ màn Cấu hình hệ thống (bàn giao 2026-11-28): chỉ xếp hàng nội dung cố định, cần quyền sửa cấu hình.</summary>
public sealed class DeliveryTestTests : IDisposable
{
    private readonly TestApp _app = new(configure: services => services.Configure<ChannelOptions>(o => { o.Sms.Mode = "File"; o.Zalo.Mode = "Disabled"; }));

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Email_test_queues_one_system_email_to_the_address()
    {
        var result = await _app.Send(new SendDeliveryTestCommand("Email", "it@benhvien.test", null));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        var message = await _app.Eml(db => db.EmailMessages.SingleAsync());
        Assert.Equal("[EMS] Thư gửi thử cấu hình", message.RenderedSubject);
        Assert.Equal("it@benhvien.test", (await _app.Eml(db => db.EmailRecipients.SingleAsync())).Address);
    }

    [Fact]
    public async Task Sms_test_queues_a_fixed_text_to_the_normalised_phone()
    {
        var result = await _app.Send(new SendDeliveryTestCommand("Sms", "0912 345 678", null));

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        var message = await _app.Eml(db => db.ChannelMessages.SingleAsync());
        Assert.Equal(("84912345678", "Delivery_Test"), (message.Address, message.SourceType));
        Assert.Contains("gửi thử cấu hình", message.Body);
    }

    [Fact]
    public async Task Disabled_channel_and_bad_address_are_rejected()
    {
        Assert.Equal("EML_CHANNEL_DISABLED", (await _app.Send(new SendDeliveryTestCommand("Zalo", "123456789", null))).Error.Code);
        Assert.True((await _app.Send(new SendDeliveryTestCommand("Email", "khong-phai-email", null))).IsFailure);
        Assert.True((await _app.Send(new SendDeliveryTestCommand("Sms", "12", null))).IsFailure);
    }

    [Fact]
    public async Task Requires_the_setting_manage_permission()
    {
        _app.Permissions.Denied.Add(SendDeliveryTestCommand.SettingManagePermission);

        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new SendDeliveryTestCommand("Email", "it@benhvien.test", null))).Error.Type);
    }
}
