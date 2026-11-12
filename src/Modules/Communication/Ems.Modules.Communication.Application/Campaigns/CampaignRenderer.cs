using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ems.Modules.Communication.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Communication.Application.Campaigns;

/// <summary>Thư đã kết xuất cho một người nhận (chưa lưu).</summary>
internal sealed record RenderedEmail(EmailRecipient Recipient, string Subject, string Body, IReadOnlyList<string> Missing, IReadOnlyList<Guid> Attachments);

/// <summary>
/// Kết xuất thư theo từng người (SQ07 "Kết xuất và kiểm tra biến", BR-EML-03) và tính mã băm ảnh chụp (BR-EML-02):
/// SHA-256 của tiêu đề, nội dung, phiên bản mẫu và danh sách người nhận đã chốt (địa chỉ, giá trị biến, tệp). Người nhận gửi thử
/// và người đã loại không thuộc ảnh chụp. Phiên bản tệp DOC bất biến nên mã phiên bản đủ đại diện nội dung tệp.
/// </summary>
internal sealed class CampaignRenderer(ICommunicationDbContext db)
{
    public Task<List<EmailRecipient>> IncludedAsync(Guid campaignId, CancellationToken cancellationToken) =>
        db.EmailRecipients.Where(r => r.EmailCampaignId == campaignId && r.Status == EmailRecipientStatus.Included)
            .OrderBy(r => r.Id).ToListAsync(cancellationToken);

    /// <summary>Biến không thuộc danh sách được phép của phiên bản mẫu (đợt tự soạn: mọi tên biến hợp lệ).</summary>
    public async Task<IReadOnlyList<string>> DisallowedVariablesAsync(EmailCampaign campaign, CancellationToken cancellationToken)
    {
        if (campaign.EmailTemplateVersionId is not { } versionId) return [];
        var version = await db.EmailTemplateVersions.AsNoTracking().FirstAsync(v => v.Id == versionId, cancellationToken);
        return TemplateText.VariablesIn(campaign.Subject, campaign.Body).Except(version.Variables).ToList();
    }

    public static RenderedEmail Render(EmailCampaign campaign, EmailRecipient recipient)
    {
        var snapshot = recipient.Snapshot;
        var (subject, missingSubject) = TemplateText.Render(campaign.Subject, snapshot.Variables, html: false);
        var (body, missingBody) = TemplateText.Render(campaign.Body, snapshot.Variables, html: true);
        return new RenderedEmail(recipient, subject, body, missingSubject.Union(missingBody).ToList(), snapshot.Attachments);
    }

    public static string Hash(EmailCampaign campaign, IEnumerable<EmailRecipient> included)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            subject = campaign.Subject,
            body = campaign.Body,
            template = campaign.EmailTemplateVersionId,
            recipients = included.OrderBy(r => r.Id).Select(r => new { r.Id, address = r.Address, r.EmployeeId, snapshot = r.PersonalizationSnapshot }),
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
