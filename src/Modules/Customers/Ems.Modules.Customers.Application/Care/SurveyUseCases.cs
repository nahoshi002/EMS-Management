using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Customers.Application.Care;

// Khảo sát hài lòng qua đường dẫn công khai (chốt 2026-11-14): chương trình chăm sóc có biến {{Survey_Link}} → mỗi người liên hệ một mã ngẫu nhiên (256 bit,
// chỉ lưu SHA-256), hạn `Crm:Survey:ValidDays`; người nhận mở đường dẫn không cần đăng nhập, chấm 1–5 + góp ý một lần → CRM ghi tương tác Survey (FR-CRM-003).

/// <summary>Cấu hình "Crm:Survey".</summary>
public sealed class CareSurveyOptions
{
    /// <summary>Địa chỉ trang khảo sát công khai, vd https://ems.benhvien.vn/survey (mã được nối sau). Trống → chương trình có {{Survey_Link}} báo lỗi.</summary>
    public string? PublicBaseUrl { get; set; }

    public int ValidDays { get; set; } = 14;

    public string Question { get; set; } = "Anh/chị hài lòng thế nào với dịch vụ của chúng tôi?";
}

[RequirePermission(CustomerPermissions.ReportRead)]
public sealed record ListSurveyResponsesQuery(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<SurveyResponseViewDto>>;

/// <summary>Tạo lời mời (dùng trong chương trình chăm sóc): trả thực thể chưa thêm vào DbContext và đường dẫn chứa mã gốc.</summary>
public sealed class SurveyLinks(IOptions<CareSurveyOptions> options, TimeProvider clock)
{
    public const string Placeholder = "{{Survey_Link}}";

    public bool Configured => !string.IsNullOrWhiteSpace(options.Value.PublicBaseUrl);

    public (SurveyInvitation Invitation, string Url) Create(Guid companyId, Guid customerId, Guid contactId, Guid? runId)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var invitation = SurveyInvitation.Create(companyId, customerId, contactId, runId, Hash(token),
            clock.GetUtcNow().AddDays(Math.Clamp(options.Value.ValidDays, 1, 90)));
        return (invitation, $"{options.Value.PublicBaseUrl!.TrimEnd('/')}/{token}");
    }

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}

/// <summary>Trang khảo sát công khai: nhận diện lời mời theo mã (mọi công ty), đọc và trả lời. Không cần quyền – mã là bằng chứng.</summary>
public sealed class SurveyResponder(ICustomersDbContext db, IPurchaseModuleApi partners, IOptions<CareSurveyOptions> options, TimeProvider clock)
{
    /// <summary>Lời mời theo mã (bỏ lọc công ty) – null nếu mã sai.</summary>
    public async Task<(Guid Id, Guid CompanyId)?> IdentifyAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return null;
        var hash = SurveyLinks.Hash(token);
        var found = await db.SurveyInvitations.IgnoreQueryFilters().AsNoTracking().Where(s => s.TokenHash == hash)
            .Select(s => new { s.Id, s.CompanyId }).FirstOrDefaultAsync(cancellationToken);
        return found is null ? null : (found.Id, found.CompanyId);
    }

    /// <summary>Gọi sau khi đã đặt phiên công ty của lời mời.</summary>
    public async Task<SurveyPublicDto> GetAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        var invitation = await db.SurveyInvitations.AsNoTracking().SingleAsync(s => s.Id == invitationId, cancellationToken);
        return new SurveyPublicDto(await OrganisationNameAsync(invitation.CustomerId, cancellationToken),
            await db.Contacts.AsNoTracking().Where(c => c.Id == invitation.ContactId).Select(c => c.Name).SingleAsync(cancellationToken),
            options.Value.Question, State(invitation), invitation.Score, invitation.ExpiresAt);
    }

    public async Task<Result<SurveyPublicDto>> AnswerAsync(Guid invitationId, AnswerSurveyRequest request, CancellationToken cancellationToken)
    {
        var invitation = await db.SurveyInvitations.SingleAsync(s => s.Id == invitationId, cancellationToken);
        var now = clock.GetUtcNow();
        try
        {
            invitation.Answer(request.Score, request.Comment, now);
        }
        catch (DomainException ex)
        {
            return ex.Error; // ngoài pipeline mediator: tự đổi lỗi nghiệp vụ thành Result
        }
        var interaction = Interaction.Create(invitation.CompanyId, invitation.CustomerId, invitation.ContactId, null, InteractionType.Survey, now,
            $"Khảo sát hài lòng: {request.Score}/5." + (string.IsNullOrWhiteSpace(invitation.Comment) ? "" : $" Góp ý: {invitation.Comment}"));
        db.Interactions.Add(interaction);
        invitation.LinkInteraction(interaction.Id);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(invitationId, cancellationToken);
    }

    private string State(SurveyInvitation invitation) =>
        invitation.Status == SurveyInvitationStatus.Answered ? "Answered" : invitation.IsOpen(clock.GetUtcNow()) ? "Open" : "Expired";

    private async Task<string> OrganisationNameAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var partnerId = await db.Customers.AsNoTracking().Where(c => c.Id == customerId).Select(c => c.PartnerId).SingleAsync(cancellationToken);
        return (await partners.GetPartnerProfilesAsync([partnerId], cancellationToken)).GetValueOrDefault(partnerId)?.Name ?? "";
    }
}

internal sealed class SurveyQueryHandlers(ICustomersDbContext db, CustomerAccess access, IPurchaseModuleApi partners, TimeProvider clock)
    : IQueryHandler<ListSurveyResponsesQuery, IReadOnlyList<SurveyResponseViewDto>>
{
    public async Task<Result<IReadOnlyList<SurveyResponseViewDto>>> Handle(ListSurveyResponsesQuery query, CancellationToken cancellationToken)
    {
        var from = EmsTime.StartOfLocalDayUtc(query.From);
        var to = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var scope = (await access.CustomerIdsAsync(db, CustomerPermissions.ReportRead, cancellationToken))?.ToList();
        var rows = await db.SurveyInvitations.AsNoTracking().Where(s => s.CreatedAt >= from && s.CreatedAt < to)
            .WhereIf(scope is not null, s => scope!.Contains(s.CustomerId)).OrderByDescending(s => s.CreatedAt).Take(1000).ToListAsync(cancellationToken);
        var contactIds = rows.Select(r => r.ContactId).Distinct().ToList();
        var contacts = await db.Contacts.AsNoTracking().Where(c => contactIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var customerIds = rows.Select(r => r.CustomerId).Distinct().ToList();
        var customerPartners = await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.PartnerId,
            cancellationToken);
        var names = await partners.GetPartnerProfilesAsync(customerPartners.Values.Distinct().ToList(), cancellationToken);
        var runIds = rows.Select(r => r.CareProgramRunId).OfType<Guid>().Distinct().ToList();
        var programs = await (from run in db.CareProgramRuns.AsNoTracking()
                              join program in db.CarePrograms.AsNoTracking() on run.CareProgramId equals program.Id
                              where runIds.Contains(run.Id)
                              select new { run.Id, program.Name }).ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var now = clock.GetUtcNow();
        return rows.Select(r => new SurveyResponseViewDto(r.Id, r.CustomerId,
            names.GetValueOrDefault(customerPartners.GetValueOrDefault(r.CustomerId))?.Name ?? "", r.ContactId, contacts.GetValueOrDefault(r.ContactId) ?? "",
            r.Status == SurveyInvitationStatus.Answered ? "Answered" : r.IsOpen(now) ? "Open" : "Expired", r.Score, r.Comment, r.CreatedAt, r.ExpiresAt,
            r.AnsweredAt, r.CareProgramRunId is { } id ? programs.GetValueOrDefault(id) : null)).ToList();
    }
}

/// <summary>Thống kê khảo sát cho báo cáo CRM (lời mời tạo trong kỳ, thuộc tập khách hàng được tính).</summary>
internal static class SurveyStats
{
    /// <param name="customerIds">null = mọi khách hàng (phạm vi toàn công ty) – không gửi danh sách mã về máy chủ CSDL.</param>
    public static async Task<SurveyStatsDto> ComputeAsync(ICustomersDbContext db, IReadOnlyCollection<Guid>? customerIds, DateTimeOffset from, DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var rows = await db.SurveyInvitations.AsNoTracking().Where(s => (customerIds == null || customerIds.Contains(s.CustomerId)) && s.CreatedAt >= from && s.CreatedAt < to)
            .Select(s => new { s.Status, s.Score }).ToListAsync(cancellationToken);
        var scores = rows.Where(r => r.Status == SurveyInvitationStatus.Answered && r.Score is not null).Select(r => r.Score!.Value).ToList();
        return new SurveyStatsDto(rows.Count, scores.Count, scores.Count == 0 ? null : Math.Round((decimal)scores.Average(), 2),
            Enumerable.Range(1, 5).ToDictionary(s => s.ToString(), s => scores.Count(x => x == s)));
    }
}
