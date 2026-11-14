using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Communication.Application.Campaigns;

/// <summary>
/// Thư hệ thống một người nhận, gửi ngay (chốt 2026-11-14 – thông báo cổng EXT): lưu đúng mô hình đợt/người nhận/thư của sổ 06 (để Worker gửi, ghi
/// Email_Attempt, đối soát, ghi tương tác CRM), duyệt tự động thay cho SYS và ghi Audit_Log "System_Send" (nguồn, lý do). Không kiểm quyền EML của người
/// gọi – phân hệ gọi chỉ dùng cho loại thông báo đã chốt là tự động.
/// </summary>
internal sealed class SystemEmailSender(ICommunicationDbContext db, ICurrentUser currentUser, TimeProvider clock) : ISystemEmailSender
{
    public async Task<Result<Guid>> SendAsync(SystemEmailRequest request, CancellationToken cancellationToken = default)
    {
        var address = request.Address?.Trim();
        if (!EmailRecipient.IsValidAddress(address)) return CommunicationErrors.RecipientAddressInvalid;

        // Khóa Guid do EF sinh khi Add (ADR-0003): thêm đợt rồi người nhận trước khi tính hash và tạo thư.
        var campaign = EmailCampaign.Create(currentUser.CompanyId, null, request.Subject, request.HtmlBody);
        db.EmailCampaigns.Add(campaign);
        var recipient = EmailRecipient.Create(currentUser.CompanyId, campaign.Id, null, address!, PersonalizationSnapshot.Empty,
            EmailRecipientStatus.Included, request.ContactId);
        db.EmailRecipients.Add(recipient);
        var hash = CampaignRenderer.Hash(campaign, [recipient]);
        var now = clock.GetUtcNow();
        campaign.ApproveAutomatically(hash);
        campaign.Schedule(hash, now);
        var rendered = CampaignRenderer.Render(campaign, recipient);
        db.EmailMessages.Add(EmailMessage.Create(currentUser.CompanyId, campaign.Id, recipient.Id, rendered.Subject, rendered.Body, null, now));
        db.RecordAccess("Email_Campaign", campaign.Id, "System_Send",
            new { sourceType = request.SourceType, sourceId = request.SourceId, reason = request.Reason, recipients = 1, hash });
        await db.SaveChangesAsync(cancellationToken);
        return campaign.Id;
    }
}
