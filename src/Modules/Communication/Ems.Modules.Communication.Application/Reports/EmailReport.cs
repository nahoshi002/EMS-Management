using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Communication.Application.Reports;

/// <summary>
/// API-EML-06: đợt gửi tạo trong kỳ [From, To) (mặc định tháng hiện tại, giờ Việt Nam) theo trạng thái; thư của các đợt đó theo trạng thái
/// (FR-EML-010 – tiếp nhận, phát, trả lại, lỗi, chưa rõ tách riêng); thư Unknown đang chờ đối soát (FR-EML-011, mọi kỳ).
/// Chỉ gồm đợt trong phạm vi EML.EmailCampaign.Read. Đồng bộ 200 (sổ 06 chưa có bảng công việc nền).
/// </summary>
[RequirePermission(CommunicationPermissions.CampaignReport)]
public sealed record GetEmailReportQuery(DateOnly? From, DateOnly? To, bool Export) : IQuery<EmailReportDto>;

internal sealed class GetEmailReportValidator : AbstractValidator<GetEmailReportQuery>
{
    public GetEmailReportValidator()
    {
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From.HasValue && x.To.HasValue).WithMessage(_ => Texts.T("Đến ngày phải sau từ ngày."));
        RuleFor(x => x).Must(x => x.From.HasValue == x.To.HasValue).WithName("From").WithMessage(_ => Texts.T("Nhập đủ cả từ ngày và đến ngày."));
    }
}

internal sealed class GetEmailReportHandler(ICommunicationDbContext db, CampaignAccess access, TimeProvider clock)
    : IQueryHandler<GetEmailReportQuery, EmailReportDto>
{
    public async Task<Result<EmailReportDto>> Handle(GetEmailReportQuery query, CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var from = query.From ?? new DateOnly(today.Year, today.Month, 1);
        var to = query.To ?? from.AddMonths(1);
        var (fromAt, toAt) = (EmsTime.StartOfLocalDayUtc(from), EmsTime.StartOfLocalDayUtc(to));

        var visible = await access.VisibleAsync(CommunicationPermissions.CampaignRead, cancellationToken);
        var inPeriod = visible.Where(c => c.CreatedAt >= fromAt && c.CreatedAt < toAt);
        var campaigns = await inPeriod.GroupBy(c => c.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        var ids = inPeriod.Select(c => c.Id);
        var tests = db.EmailRecipients.Where(r => r.Status == EmailRecipientStatus.Test).Select(r => r.Id);
        var messages = await db.EmailMessages.Where(m => ids.Contains(m.EmailCampaignId) && !tests.Contains(m.EmailRecipientId))
            .GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

        var all = visible.Select(c => c.Id);
        var unknown = await (from m in db.EmailMessages.AsNoTracking()
                             join r in db.EmailRecipients.AsNoTracking() on m.EmailRecipientId equals r.Id
                             where m.Status == EmailMessageStatus.Unknown && all.Contains(m.EmailCampaignId)
                             orderby m.UpdatedAt
                             select new UnknownMessageDto(m.Id, m.EmailCampaignId, r.Address, m.RenderedSubject,
                                 db.EmailAttempts.Where(a => a.EmailMessageId == m.Id).Max(a => (DateTimeOffset?)a.OccurredAt)))
            .ToListAsync(cancellationToken);

        if (query.Export)
        {
            db.RecordAccess("Email_Campaign_Report", null, "Export", new { from, to });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new EmailReportDto(from, to,
            campaigns.OrderBy(c => c.Key).Select(c => new CampaignStatusCountDto(c.Key.ToString(), c.Count)).ToList(),
            messages.OrderBy(m => m.Key).Select(m => new MessageStatusCountDto(m.Key.ToString(), m.Count)).ToList(), unknown);
    }
}

public static class EmailReportCsv
{
    /// <summary><paramref name="section"/>: Messages (mặc định), Campaigns, Unknown.</summary>
    public static byte[] Write(EmailReportDto report, string? section) => section?.ToLowerInvariant() switch
    {
        "campaigns" => Csv.Write(new[] { new[] { "Email_Campaign_Status", "So_Dot" } }
            .Concat(report.Campaigns.Select(c => new[] { c.Status, c.Count.ToString() }))),
        "unknown" => Csv.Write(new[] { new[] { "Email_Message_ID", "Email_Campaign_ID", "Email_Recipient_Address", "Email_Message_Rendered_Subject", "Lan_Thu_Cuoi" } }
            .Concat(report.NeedsReconciliation.Select(u => new[] { u.MessageId.ToString(), u.CampaignId.ToString(), u.Address, u.Subject,
                u.LastAttemptAt?.ToString("yyyy-MM-ddTHH:mm:sszzz") }))),
        _ => Csv.Write(new[] { new[] { "Email_Message_Status", "So_Thu" } }
            .Concat(report.Messages.Select(m => new[] { m.Status, m.Count.ToString() }))),
    };
}
