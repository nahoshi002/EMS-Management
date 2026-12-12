using System.Net;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Cases.Application.Portal;

/// <summary>Sự việc báo cho khách hàng đã gửi hồ sơ qua cổng.</summary>
internal enum PortalEvent
{
    InfoRequested,
    Message,
    Closed,

    /// <summary>B11 (SQ10): xác nhận đơn vị đã tiếp nhận hồ sơ.</summary>
    Received,
}

/// <summary>
/// Thông báo cổng EXT (chốt 2026-11-14): đơn vị yêu cầu bổ sung, trao đổi công khai, phản hồi đóng hồ sơ → email tự động (không qua duyệt đợt) tới người liên
/// hệ đã gửi hồ sơ qua cổng + thông báo trên cổng; hồ sơ mới từ cổng → thông báo cho người phụ trách khách hàng. Lỗi gửi không làm hỏng thao tác chính.
/// </summary>
internal sealed class PortalNotifier(
    ICustomerModuleApi customers,
    ISystemEmailSender emails,
    INotificationPublisher notifications,
    TimeProvider clock,
    ILogger<PortalNotifier> logger,
    Ems.BuildingBlocks.Application.Localization.IUserLanguages languages)
{
    /// <summary>Loại nguồn thông báo trên cổng (mở trang hồ sơ của cổng, kiểm quyền theo liên kết người liên hệ).</summary>
    public const string SourceType = "Portal_Case";

    private static readonly Dictionary<PortalEvent, string> Titles = new()
    {
        [PortalEvent.InfoRequested] = "Đơn vị đề nghị bổ sung thông tin",
        [PortalEvent.Message] = "Đơn vị gửi trao đổi mới",
        [PortalEvent.Closed] = "Hồ sơ đã có kết quả và được đóng",
        [PortalEvent.Received] = "Đơn vị đã tiếp nhận hồ sơ",
    };

    /// <summary>Người liên hệ gửi hồ sơ qua cổng (liên kết còn dùng, đúng khách hàng của hồ sơ); null = hồ sơ không gửi qua cổng.</summary>
    public async Task<PortalIdentity?> SubmitterAsync(Case item, CancellationToken cancellationToken)
    {
        if (item.CustomerId is not { } customerId || item.CreatedByUserId is not { } creator) return null;
        var identity = await customers.GetPortalIdentityAsync(creator, cancellationToken);
        return identity?.CustomerId == customerId ? identity : null;
    }

    /// <summary>Trả true nếu đã lập thư email cho người gửi.</summary>
    public async Task<bool> NotifyCustomerAsync(Case item, PortalEvent what, string content, CancellationToken cancellationToken)
    {
        if (await SubmitterAsync(item, cancellationToken) is not { } submitter) return false;
        string Title() => Texts.F("Hồ sơ {0}: {1}", item.Number, Texts.T(Titles[what]));
        try
        {
            await notifications.PublishAsync(NotificationRequest.Localized([submitter.UserId], SourceType, item.Id, Title,
                $"Portal_{what}:{item.Id:N}:{clock.GetUtcNow():yyyyMMddHHmmssfff}"), cancellationToken);
            if (string.IsNullOrWhiteSpace(submitter.ContactEmail)) return false;
            // Đa ngôn ngữ (ADR-0013): email theo ngôn ngữ tài khoản cổng của người liên hệ.
            var language = (await languages.GetAsync([submitter.UserId], cancellationToken)).GetValueOrDefault(submitter.UserId);
            string title, body;
            using (LanguageContext.Use(language))
            {
                title = Title();
                body = Texts.F("<p>Kính gửi {0},</p><p>{1} – hồ sơ <b>{2}</b>:</p>", Encode(submitter.ContactName), Encode(Texts.T(Titles[what])), Encode(item.Number))
                       + $"<blockquote>{Encode(content.Trim()).Replace("\n", "<br/>")}</blockquote>"
                       + Texts.T("<p>Quý khách xem chi tiết và trả lời trên cổng khách hàng.</p>");
            }
            var sent = await emails.SendAsync(new SystemEmailRequest(submitter.ContactEmail, title, body, submitter.ContactId, CaseWorkflow.Type, item.Id,
                $"Cổng EXT – {what}"), cancellationToken);
            if (sent.IsFailure) logger.LogWarning("Không lập được email {Event} cho hồ sơ {CaseId}: {Code}", what, item.Id, sent.Error.Code);
            return sent.IsSuccess;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Lỗi thông báo cổng {Event} cho hồ sơ {CaseId}", what, item.Id);
            return false;
        }
    }

    /// <summary>Hồ sơ mới từ cổng → thông báo cho người phụ trách khách hàng.</summary>
    public async Task NotifyOwnerOfNewCaseAsync(Case item, PortalIdentity submitter, CancellationToken cancellationToken)
    {
        try
        {
            await notifications.PublishAsync(NotificationRequest.Localized([submitter.CustomerOwnerUserId], CaseWorkflow.Type, item.Id,
                () => Texts.F("Hồ sơ mới từ cổng: {0} – {1} ({2})", item.Number, submitter.CustomerName, submitter.ContactName), $"Portal_New:{item.Id:N}"),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Lỗi thông báo hồ sơ mới từ cổng {CaseId}", item.Id);
        }
    }

    /// <summary>Mã hóa HTML và cả dấu ngoặc nhọn (EML coi <c>{{…}}</c> là biến).</summary>
    private static string Encode(string text) => WebUtility.HtmlEncode(text).Replace("{", "&#123;").Replace("}", "&#125;");
}

/// <summary>Mở thông báo cổng: tài khoản cổng xem được hồ sơ khi hồ sơ thuộc khách hàng của người liên hệ (cùng điều kiện danh sách cổng).</summary>
internal sealed class PortalCaseResourceAccess(ICasesDbContext db, ICustomerModuleApi customers, ICurrentUser currentUser, IPermissionService permissions)
    : IResourceAccessProvider
{
    public string ResourceType => PortalNotifier.SourceType;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.Cases.AnyAsync(c => c.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        if (!await permissions.HasPermissionAsync(CasePermissions.PortalUse, cancellationToken)) return false;
        if (await customers.GetPortalIdentityAsync(currentUser.UserId, cancellationToken) is not { } me) return false;
        return await PortalCaseHandlers.Visible(db, me).AnyAsync(c => c.Id == resourceId, cancellationToken);
    }
}
