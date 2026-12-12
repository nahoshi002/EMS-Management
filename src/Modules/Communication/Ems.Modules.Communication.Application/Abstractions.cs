using System.Linq.Expressions;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Communication.Application;

public interface ICommunicationDbContext : IUnitOfWork
{
    DbSet<EmailTemplate> EmailTemplates { get; }
    DbSet<EmailTemplateVersion> EmailTemplateVersions { get; }
    DbSet<EmailCampaign> EmailCampaigns { get; }
    DbSet<EmailRecipient> EmailRecipients { get; }
    DbSet<EmailMessage> EmailMessages { get; }
    DbSet<EmailAttempt> EmailAttempts { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<ChannelMessage> ChannelMessages { get; }

    DbSet<ZaloOAConnection> ZaloOAConnections { get; }

    DbSet<ZaloTemplate> ZaloTemplates { get; }

    DbSet<ZaloOAFollower> ZaloOAFollowers { get; }
    DbSet<MobileDevice> MobileDevices { get; }
}

/// <summary>
/// Mã quyền EML (chủ nghiệp vụ "Quản trị thông báo" – sổ 06). Chốt (API-EML-08), trình (API-EML-05), xếp lịch, hủy, gửi thử, chia sẻ tệp ra ngoài
/// là các quyền riêng (BR-WF-02); duyệt thuộc SYS Workflow. Thông báo của chính mình chỉ cần đăng nhập.
/// </summary>
public static class CommunicationPermissions
{
    [PermissionInfo("Xem mẫu email", "Mở danh sách và chi tiết mẫu email cùng các phiên bản.")]
    public const string TemplateRead = "EML.EmailTemplate.Read";
    [PermissionInfo("Quản lý mẫu email", "Tạo mẫu, tạo/sửa/kích hoạt phiên bản, ngừng sử dụng mẫu.")]
    public const string TemplateManage = "EML.EmailTemplate.Manage";

    [PermissionInfo("Xem đợt gửi email", "Mở danh sách, chi tiết, người nhận và xem trước đợt gửi email trong phạm vi.")]
    public const string CampaignRead = "EML.EmailCampaign.Read";
    [PermissionInfo("Tạo đợt gửi email", "Tạo đợt gửi email nháp.")]
    public const string CampaignCreate = "EML.EmailCampaign.Create";
    [PermissionInfo("Soạn đợt gửi email", "Sửa nội dung, thêm/bỏ người nhận, giá trị biến và tệp đính kèm của đợt nháp.")]
    public const string CampaignUpdate = "EML.EmailCampaign.Update";

    /// <summary>API-EML-08: chốt ảnh chụp nội dung, người nhận, tệp.</summary>
    [PermissionInfo("Chốt đợt gửi email", "Chốt nội dung và danh sách người nhận trước khi trình duyệt.")]
    public const string CampaignApprove = "EML.EmailCampaign.Approve";

    [PermissionInfo("Trình duyệt đợt gửi email", "Trình đợt gửi đã chốt vào quy trình duyệt.")]
    public const string CampaignSubmit = "EML.EmailCampaign.Submit";
    [PermissionInfo("Hẹn giờ gửi email", "Đặt thời điểm gửi cho đợt đã duyệt.")]
    public const string CampaignSchedule = "EML.EmailCampaign.Schedule";
    [PermissionInfo("Hủy đợt gửi email", "Hủy đợt gửi chưa gửi xong.")]
    public const string CampaignCancel = "EML.EmailCampaign.Cancel";

    /// <summary>FR-EML-006: gửi thử có quyền.</summary>
    [PermissionInfo("Gửi thử email", "Gửi thử đợt email tới địa chỉ kiểm tra.")]
    public const string CampaignTestSend = "EML.EmailCampaign.TestSend";

    /// <summary>FR-EML-005: gửi tệp đính kèm tới địa chỉ ngoài hệ thống (không gắn nhân viên).</summary>
    [PermissionInfo("Gửi email ra ngoài tổ chức", "Cho phép đợt gửi có người nhận bên ngoài (khách hàng, đối tác).")]
    public const string CampaignShareExternal = "EML.EmailCampaign.ShareExternal";

    [PermissionInfo("Xem báo cáo email", "Báo cáo kết quả gửi: đã gửi, tới hộp thư, bị trả về, lỗi.")]
    public const string CampaignReport = "EML.EmailCampaign.Report";

    /// <summary>Xem thư thực tế (nội dung đã cá nhân hóa) và các lần gửi.</summary>
    [PermissionInfo("Xem thư đã gửi", "Xem từng thư và các lần gửi của đợt email.")]
    public const string MessageRead = "EML.EmailMessage.Read";

    /// <summary>FR-EML-011, SQ08: đối soát thư kết quả chưa rõ, ghi nhận phát/trả lại.</summary>
    [PermissionInfo("Đối soát thư email", "Ghi kết quả đối soát cho thư chưa rõ trạng thái với nhà cung cấp.")]
    public const string MessageReconcile = "EML.EmailMessage.Reconcile";

    /// <summary>Kênh SMS / Zalo OA (chốt 2026-11-14): theo dõi tin đã xếp hàng/gửi.</summary>
    [PermissionInfo("Xem tin SMS/Zalo", "Theo dõi tin SMS/Zalo OA đã xếp hàng, đã gửi, lỗi.")]
    public const string ChannelMessageRead = "EML.ChannelMessage.Read";

    /// <summary>Gửi lại tin thất bại.</summary>
    [PermissionInfo("Gửi lại tin SMS/Zalo", "Gửi lại tin SMS/Zalo bị lỗi.")]
    public const string ChannelMessageManage = "EML.ChannelMessage.Manage";

    /// <summary>Kết nối/ngắt kết nối Zalo OA (dán refresh token) – cho phép gửi tin thay mặt OA của bệnh viện.</summary>
    [PermissionInfo("Quản lý Zalo OA", "Kết nối/ngắt kết nối Official Account Zalo (refresh token), đồng bộ và đặt cách điền mẫu tin ZBS (tính phí), mẫu dự phòng.", Sensitive = true)]
    public const string ZaloOaManage = "EML.ZaloOa.Manage";
}

internal sealed class CommunicationPermissionProvider() : ConstantsPermissionProvider(typeof(CommunicationPermissions));

/// <summary>Giới hạn thử lại khi lỗi tạm thời (FR-EML-011) – giả định kỹ thuật, cấu hình mục "Email".</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public int MaxAttempts { get; set; } = 3;
}

// ---- Cổng gửi thư (D09, NV-04 – nhà cung cấp chưa chốt; bản cài đặt ở Infrastructure) ----

public sealed record EmailAttachment(string FileName, string MimeType, byte[] Content);

/// <summary>Thư gửi đi; <paramref name="MessageId"/> dùng làm Message-ID để đối soát với nhà cung cấp.</summary>
public sealed record EmailEnvelope(Guid MessageId, string To, string Subject, string HtmlBody, IReadOnlyList<EmailAttachment> Attachments);

/// <summary>AC14: kết quả xác định (tiếp nhận / lỗi tạm thời / lỗi hẳn) hoặc chưa rõ (mất phản hồi sau khi có thể đã gửi).</summary>
public enum EmailSendOutcome
{
    Accepted,
    TransientFailure,
    PermanentFailure,
    Unknown,
}

public sealed record EmailSendResult(EmailSendOutcome Outcome, string? ProviderMessageId = null, string? ResponseCode = null, string? ErrorSummary = null);

/// <summary>
/// Dịch vụ email. KHÔNG gọi trong transaction CSDL (quy tắc 8). Không được ném lỗi cho kết quả chưa rõ: trả <see cref="EmailSendOutcome.Unknown"/>.
/// Tóm tắt lỗi không chứa mật khẩu, token (NFR-SEC-003).
/// </summary>
public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(EmailEnvelope envelope, CancellationToken cancellationToken);
}

/// <summary>Phạm vi đợt gửi (FR-IAM-004): Company, Self (người tạo), Assigned_Record (Email_Campaign_ID). Ngoài phạm vi → 404.</summary>
internal sealed class CampaignAccess(ICommunicationDbContext db, IPermissionService permissions, ICurrentUser currentUser, IScopeDenials? denials = null)
{
    public async Task<IQueryable<EmailCampaign>> VisibleAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.HasCompany()) return db.EmailCampaigns;
        var records = scopes.AssignedIds().ToList();
        Guid? self = scopes.HasSelf() ? currentUser.UserId : null;
        Expression<Func<EmailCampaign, bool>> predicate = c => records.Contains(c.Id) || (self != null && c.CreatedByUserId == self);
        return db.EmailCampaigns.Where(predicate);
    }

    public async Task<EmailCampaign?> FindAsync(string permissionCode, Guid id, CancellationToken cancellationToken)
    {
        var campaign = await (await VisibleAsync(permissionCode, cancellationToken)).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        // LN-C17: đợt gửi có thật nhưng ngoài phạm vi → pipeline ghi "Access_Denied" nếu yêu cầu trả 404.
        if (campaign is null && await db.EmailCampaigns.AnyAsync(c => c.Id == id, cancellationToken)) denials?.OutOfScope("Email_Campaign", id);
        return campaign;
    }
}
