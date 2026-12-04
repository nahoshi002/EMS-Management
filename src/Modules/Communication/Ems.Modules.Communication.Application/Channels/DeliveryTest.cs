using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Communication.Application.Channels;

/// <summary>
/// Gửi thử cấu hình (bàn giao/cài đặt 2026-11-28): quản trị cấu hình gửi MỘT tin nội dung cố định tới địa chỉ thử để kiểm SMTP / SMS / Zalo vừa nhập trên
/// màn Cấu hình hệ thống. Chỉ xếp hàng (thư hệ thống / tin kênh) – Worker gửi như mọi tin, kết quả xem ở Thư đã gửi và Tin SMS/Zalo; không gọi nhà cung
/// cấp trong transaction (AGENTS quy tắc 8). Nội dung cố định nên không dùng được để gửi tin tùy ý.
/// </summary>
/// <param name="Channel">Email, Sms, Zalo (Zalo user id) hoặc Zalo_Template (số điện thoại + mẫu ZBS đã duyệt).</param>
[RequirePermission(SettingManagePermission)]
public sealed record SendDeliveryTestCommand(string Channel, string Address, Guid? ZaloTemplateId) : ICommand<DeliveryTestResult>
{
    /// <summary>Quyền sửa cấu hình hệ thống (SYS) – người nhập tham số là người gửi thử.</summary>
    public const string SettingManagePermission = "SYS.Setting.Manage";
}

/// <param name="Id">Mã đợt thư (Email) hoặc mã tin kênh (Sms/Zalo).</param>
public sealed record DeliveryTestResult(Guid Id, string Channel);

internal sealed class DeliveryTestHandler(ISystemEmailSender email, IChannelMessageSender channels, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<SendDeliveryTestCommand, DeliveryTestResult>
{
    internal const string SourceType = "Delivery_Test";

    public async Task<Result<DeliveryTestResult>> Handle(SendDeliveryTestCommand command, CancellationToken cancellationToken)
    {
        var at = Ems.SharedKernel.Time.EmsTime.FormatLocal(clock.GetUtcNow());
        var text = Texts.F("EMS gửi thử cấu hình lúc {0}. Nhận được tin này nghĩa là cấu hình gửi đang hoạt động.", at);
        if (string.Equals(command.Channel, "Email", StringComparison.OrdinalIgnoreCase))
        {
            var sent = await email.SendAsync(new SystemEmailRequest(command.Address, Texts.T("[EMS] Thư gửi thử cấu hình"),
                $"<p>{text}</p>" + Texts.T("<p>Thư tự động từ màn Cấu hình hệ thống – không cần trả lời.</p>"), null, SourceType, currentUser.UserId,
                "Gửi thử cấu hình SMTP"), cancellationToken);
            return sent.IsSuccess ? new DeliveryTestResult(sent.Value, "Email") : sent.Error;
        }
        var queued = await channels.QueueAsync(new ChannelMessageRequest(command.Channel, command.Address, text, null, SourceType, currentUser.UserId,
            command.ZaloTemplateId, new Dictionary<string, string> { ["Message"] = text }), cancellationToken);
        return queued.IsSuccess ? new DeliveryTestResult(queued.Value, command.Channel) : queued.Error;
    }
}
