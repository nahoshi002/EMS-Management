using Ems.BuildingBlocks.Application.Messaging;
using Ems.Modules.Communication.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Communication.Application.Campaigns;

/// <summary>
/// Đợt gửi nháp cho phân hệ khác (vd CASE phản hồi khách hàng – FR-CASE-006): đi qua đúng lệnh tạo đợt và thêm người nhận của EML (kiểm quyền EML,
/// chốt danh sách theo phạm vi CRM). Không gửi ngay – người dùng chốt, trình duyệt, xếp lịch như mọi đợt (FR-EML, BR-EML-02).
/// </summary>
internal sealed class EmailDraftFactory(ISender sender) : IEmailDraftFactory
{
    public async Task<Result<EmailDraftInfo>> CreateCustomerDraftAsync(string subject, string htmlBody, IReadOnlyCollection<Guid> customerIds,
        CancellationToken cancellationToken = default)
    {
        var campaign = await sender.Send(new CreateEmailCampaignCommand(null, subject, htmlBody), cancellationToken);
        if (campaign.IsFailure) return campaign.Error;
        var added = await sender.Send(new AddEmailRecipientsCommand(campaign.Value.Id, null, null, null, null, null, customerIds.ToList()), cancellationToken);
        if (added.IsFailure) return added.Error;
        return new EmailDraftInfo(campaign.Value.Id, added.Value.Included);
    }
}
