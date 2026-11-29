using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Customers.Application.Care;

// Người dùng Zalo quan tâm OA (quyết định chủ dự án 2026-11-23): EML lưu người quan tâm từ webhook; người dùng chia sẻ thông tin có số điện thoại → tự gắn
// người liên hệ trùng số (chỉ khi đúng một người liên hệ đang dùng khớp và người đó chưa gắn Zalo khác); còn lại nhân viên gắn tay. Gắn = Contact_Detail_Zalo_User_ID.

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListZaloFollowersQuery(string? Search) : IQuery<IReadOnlyList<ZaloFollowerDto>>;

/// <summary>Mẫu ZBS để chọn khi gửi tin chăm sóc / soạn chương trình chăm sóc (tên, đơn giá, dùng được chưa) – người xem khách hàng.</summary>
[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListZaloTemplateOptionsQuery : IQuery<IReadOnlyList<ZaloTemplateOption>>;

[RequirePermission(CustomerPermissions.ContactManage)]
public sealed record LinkZaloFollowerCommand(string UserId, Guid? ContactId) : ICommand<ZaloFollowerDto>;

[RequirePermission(CustomerPermissions.ContactManage)]
public sealed record RequestZaloUserInfoCommand(string UserId) : ICommand<ZaloFollowerDto>;

internal sealed class ZaloFollowerHandlers(ICustomersDbContext db, ICurrentUser currentUser, CustomerAccess access, IZaloOaDirectory zalo,
    IPurchaseModuleApi partners) :
    IQueryHandler<ListZaloFollowersQuery, IReadOnlyList<ZaloFollowerDto>>,
    ICommandHandler<LinkZaloFollowerCommand, ZaloFollowerDto>,
    ICommandHandler<RequestZaloUserInfoCommand, ZaloFollowerDto>,
    IQueryHandler<ListZaloTemplateOptionsQuery, IReadOnlyList<ZaloTemplateOption>>
{
    public async Task<Result<IReadOnlyList<ZaloTemplateOption>>> Handle(ListZaloTemplateOptionsQuery query, CancellationToken cancellationToken) =>
        Result.Success(await zalo.ListTemplatesAsync(cancellationToken));

    public async Task<Result<IReadOnlyList<ZaloFollowerDto>>> Handle(ListZaloFollowersQuery query, CancellationToken cancellationToken)
    {
        var followers = await zalo.ListFollowersAsync(query.Search, cancellationToken);
        return (await ViewAsync(followers, cancellationToken)).ToList();
    }

    public async Task<Result<ZaloFollowerDto>> Handle(LinkZaloFollowerCommand command, CancellationToken cancellationToken)
    {
        var follower = await zalo.GetFollowerAsync(command.UserId, cancellationToken);
        if (follower is null) return CommonErrors.NotFound("Zalo_Follower");
        var linked = await db.ContactDetails.Where(d => d.ZaloUserId == command.UserId).ToListAsync(cancellationToken);
        if (command.ContactId is { } contactId)
        {
            var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contactId, cancellationToken);
            if (contact is null || !await CanManageAsync(contact, cancellationToken)) return CommonErrors.NotFound(nameof(Contact));
            if (linked.Any(d => d.ContactId != contactId)) return CareErrors.ZaloUserLinkedElsewhere;
            var detail = await db.ContactDetails.FirstOrDefaultAsync(d => d.ContactId == contactId, cancellationToken);
            if (detail is null) db.ContactDetails.Add(detail = ContactDetail.Create(currentUser.CompanyId, contactId));
            detail.LinkZalo(command.UserId);
            db.RecordAccess("Contact", contactId, "Zalo_Link", new { command.UserId });
        }
        else
        {
            foreach (var detail in linked)
            {
                var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == detail.ContactId, cancellationToken);
                if (contact is null || !await CanManageAsync(contact, cancellationToken)) return CommonErrors.NotFound(nameof(Contact));
                detail.LinkZalo(null);
                db.RecordAccess("Contact", detail.ContactId, "Zalo_Unlink", new { command.UserId });
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return (await ViewAsync([follower], cancellationToken)).Single();
    }

    public async Task<Result<ZaloFollowerDto>> Handle(RequestZaloUserInfoCommand command, CancellationToken cancellationToken)
    {
        var follower = await zalo.GetFollowerAsync(command.UserId, cancellationToken);
        if (follower is null) return CommonErrors.NotFound("Zalo_Follower");
        var sent = await zalo.RequestUserInfoAsync(command.UserId, cancellationToken);
        if (sent.IsFailure) return sent.Error;
        return (await ViewAsync([follower], cancellationToken)).Single();
    }

    private async Task<bool> CanManageAsync(Contact contact, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.PartnerId == contact.PartnerId && c.Status != CustomerStatus.Merged,
            cancellationToken);
        return customer is not null && await access.CanAccessAsync(db, CustomerPermissions.ContactManage, customer.Id, cancellationToken);
    }

    /// <summary>Kèm người liên hệ đã gắn – chỉ hiện tên khi khách hàng nằm trong phạm vi xem của người dùng.</summary>
    private async Task<IEnumerable<ZaloFollowerDto>> ViewAsync(IReadOnlyList<ZaloFollowerInfo> followers, CancellationToken cancellationToken)
    {
        var ids = followers.Select(f => f.UserId).ToList();
        var details = await db.ContactDetails.AsNoTracking().Where(d => d.ZaloUserId != null && ids.Contains(d.ZaloUserId)).ToListAsync(cancellationToken);
        var contactIds = details.Select(d => d.ContactId).ToList();
        var contacts = await db.Contacts.AsNoTracking().Where(c => contactIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var partnerIds = contacts.Values.Select(c => c.PartnerId).Distinct().ToList();
        var customers = (await db.Customers.AsNoTracking().Where(c => partnerIds.Contains(c.PartnerId) && c.Status != CustomerStatus.Merged).ToListAsync(cancellationToken))
            .GroupBy(c => c.PartnerId).ToDictionary(g => g.Key, g => g.First());
        var visible = await access.CustomerIdsAsync(db, CustomerPermissions.CustomerRead, cancellationToken);
        var names = await partners.GetPartnerProfilesAsync(partnerIds, cancellationToken);
        return followers.Select(f =>
        {
            var detail = details.FirstOrDefault(d => d.ZaloUserId == f.UserId);
            Contact? contact = detail is not null && contacts.TryGetValue(detail.ContactId, out var c) ? c : null;
            Customer? customer = contact is not null && customers.TryGetValue(contact.PartnerId, out var cu) ? cu : null;
            var canSee = customer is not null && (visible is null || visible.Contains(customer.Id));
            return new ZaloFollowerDto(f.UserId, f.Status, f.Source, f.FollowedAt, f.UnfollowedAt, f.LastInteractionAt, f.SharedName, f.SharedPhone, f.SharedAt,
                canSee ? contact!.Id : null, canSee ? contact!.Name : null, canSee ? customer!.Id : null,
                canSee ? names.GetValueOrDefault(contact!.PartnerId)?.Name : null);
        });
    }
}

/// <summary>
/// Người dùng Zalo gửi thông tin (có số điện thoại) cho OA → gắn người liên hệ đang dùng có số trùng (so theo dạng 84…), chỉ khi đúng một người khớp, người đó
/// chưa gắn Zalo khác và user id chưa gắn ai. Idempotent (giao lại không đổi gì).
/// </summary>
internal sealed class ZaloUserInfoListener(ICustomersDbContext db, ILogger<ZaloUserInfoListener> logger) : IZaloUserInfoListener
{
    public async Task OnInfoSharedAsync(ZaloUserInfoShared info, CancellationToken cancellationToken = default)
    {
        var phone = NormalizePhone(info.Phone);
        if (phone is null) return;
        if (await db.ContactDetails.AnyAsync(d => d.ZaloUserId == info.UserId, cancellationToken)) return;
        // Số lưu tự do (có dấu cách, chấm, +84): lọc thô theo 3 số cuối trong SQL, so khớp chính xác sau khi chuẩn hóa.
        var tail = phone[^3..];
        var candidates = (await db.Contacts.AsNoTracking().Where(c => c.Status == ContactStatus.Active && c.Phone != null && c.Phone.Contains(tail))
                .ToListAsync(cancellationToken))
            .Where(c => NormalizePhone(c.Phone) == phone).ToList();
        if (candidates.Count != 1)
        {
            logger.LogInformation("Zalo {UserId} chia sẻ số điện thoại: {Count} người liên hệ khớp – để nhân viên gắn tay.", info.UserId, candidates.Count);
            return;
        }
        var contact = candidates[0];
        var detail = await db.ContactDetails.FirstOrDefaultAsync(d => d.ContactId == contact.Id, cancellationToken);
        if (detail is { ZaloUserId: not null }) return;
        if (detail is null) db.ContactDetails.Add(detail = ContactDetail.Create(contact.CompanyId, contact.Id));
        detail.LinkZalo(info.UserId);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Đã tự gắn Zalo {UserId} vào người liên hệ {ContactId} theo số điện thoại.", info.UserId, contact.Id);
    }

    /// <summary>Số Việt Nam 0xxxxxxxxx / +84 / 84 → 84xxxxxxxxx (như kênh SMS); không hợp lệ → null.</summary>
    internal static string? NormalizePhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("84")) digits = digits[2..];
        else if (digits.StartsWith('0')) digits = digits[1..];
        return digits.Length is 9 or 10 ? "84" + digits : null;
    }
}
