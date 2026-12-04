using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Documents.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Cases.Application.Portal;

// Cổng EXT (sổ 06 Phan_quyen: CASE/DOC "Xem; gửi bổ sung khi được phép" – hồ sơ của chính đối tác; FR-CASE-001 "hồ sơ bên ngoài có biểu mẫu và quyền
// truy cập riêng" – chốt 2026-11-14): người liên hệ gửi hồ sơ (nháp, bên xử lý tiếp nhận mới tính SLA), xem phần công khai hồ sơ của tổ chức (hồ sơ hạn chế chỉ
// hồ sơ mình gửi), gửi trao đổi/tệp khi hồ sơ chưa đóng (đang chờ bổ sung → tiếp tục xử lý), đánh giá hài lòng sau khi đóng.

[RequirePermission(CasePermissions.PortalUse)]
public sealed record ListPortalCasesQuery(CaseStatus? Status) : IQuery<IReadOnlyList<PortalCaseListItemDto>>;

[RequirePermission(CasePermissions.PortalUse)]
public sealed record GetPortalCaseOptionsQuery : IQuery<PortalCaseOptionsDto>;

[RequirePermission(CasePermissions.PortalUse)]
public sealed record GetPortalCaseQuery(Guid Id) : IQuery<PortalCaseDetailDto>;

[RequirePermission(CasePermissions.PortalUse)]
public sealed record CreatePortalCaseCommand(string Type, string Content) : ICommand<PortalCaseDetailDto>;

/// <summary>Trao đổi công khai; hồ sơ đang chờ bổ sung → nội dung bổ sung, hồ sơ tiếp tục xử lý và SLA chạy lại.</summary>
[RequirePermission(CasePermissions.PortalUse)]
public sealed record AddPortalMessageCommand(Guid Id, byte[] RowVersion, string Content) : ICommand<PortalCaseDetailDto>;

[RequirePermission(CasePermissions.PortalUse)]
public sealed record UploadPortalAttachmentCommand(Guid Id, string FileName, Stream Content) : ICommand<PortalCaseDetailDto>;

[RequirePermission(CasePermissions.PortalUse)]
public sealed record GetPortalAttachmentFileQuery(Guid Id) : IQuery<DocumentFileContent>;

[RequirePermission(CasePermissions.PortalUse)]
public sealed record RecordPortalFeedbackCommand(Guid Id, int? Satisfaction, string? Note) : ICommand<PortalCaseDetailDto>;

internal sealed class CreatePortalCaseValidator : AbstractValidator<CreatePortalCaseCommand>
{
    public CreatePortalCaseValidator()
    {
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập nội dung hồ sơ."));
    }
}

internal sealed class AddPortalMessageValidator : AbstractValidator<AddPortalMessageCommand>
{
    public AddPortalMessageValidator() => RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập nội dung."));
}

internal sealed class UploadPortalAttachmentValidator : AbstractValidator<UploadPortalAttachmentCommand>
{
    public UploadPortalAttachmentValidator()
    {
        RuleFor(x => x.FileName).Must(n => !string.IsNullOrWhiteSpace(Path.GetFileName(n))).WithMessage(_ => Texts.T("Thiếu tên tệp."));
        RuleFor(x => x.Content).NotNull().Must(s => s.CanRead && s.CanSeek).WithMessage(_ => Texts.T("Nội dung tệp không đọc được."));
    }
}

internal sealed class RecordPortalFeedbackValidator : AbstractValidator<RecordPortalFeedbackCommand>
{
    public RecordPortalFeedbackValidator()
    {
        RuleFor(x => x.Satisfaction).InclusiveBetween(1, 5).When(x => x.Satisfaction is not null).WithMessage(_ => Texts.T("Mức hài lòng từ 1 đến 5."));
        RuleFor(x => x.Note).MaximumLength(2000);
    }
}

internal sealed class PortalCaseHandlers(
    ICasesDbContext db,
    ICurrentUser currentUser,
    ISerialNumberLock serial,
    ICustomerModuleApi customers,
    IDocumentsModuleApi documents,
    INotificationPublisher notifications,
    SlaService sla,
    PortalNotifier notifier,
    IOptions<CaseOptions> options,
    TimeProvider clock) :
    IQueryHandler<ListPortalCasesQuery, IReadOnlyList<PortalCaseListItemDto>>,
    IQueryHandler<GetPortalCaseOptionsQuery, PortalCaseOptionsDto>,
    IQueryHandler<GetPortalCaseQuery, PortalCaseDetailDto>,
    ICommandHandler<CreatePortalCaseCommand, PortalCaseDetailDto>,
    ICommandHandler<AddPortalMessageCommand, PortalCaseDetailDto>,
    ICommandHandler<UploadPortalAttachmentCommand, PortalCaseDetailDto>,
    IQueryHandler<GetPortalAttachmentFileQuery, DocumentFileContent>,
    ICommandHandler<RecordPortalFeedbackCommand, PortalCaseDetailDto>
{
    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Result<IReadOnlyList<PortalCaseListItemDto>>> Handle(ListPortalCasesQuery query, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return CaseErrors.PortalNotLinked;
        var items = await Visible(me).AsNoTracking().Where(c => query.Status == null || c.Status == query.Status)
            .OrderByDescending(c => c.CreatedAt).Take(500).ToListAsync(cancellationToken);
        return items.Select(c => new PortalCaseListItemDto(c.Id, c.Number, c.Type, c.Status.ToString(), c.CreatedAt, c.CreatedByUserId == me.UserId,
            Convert.ToBase64String(c.RowVersion))).ToList();
    }

    public async Task<Result<PortalCaseOptionsDto>> Handle(GetPortalCaseOptionsQuery query, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is null) return CaseErrors.PortalNotLinked;
        return new PortalCaseOptionsDto(options.Value.Types);
    }

    public async Task<Result<PortalCaseDetailDto>> Handle(GetPortalCaseQuery query, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return CaseErrors.PortalNotLinked;
        var item = await Visible(me).AsNoTracking().FirstOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
        return item is null ? CommonErrors.NotFound(nameof(Case)) : await DetailAsync(item, me, cancellationToken);
    }

    public async Task<Result<PortalCaseDetailDto>> Handle(CreatePortalCaseCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return CaseErrors.PortalNotLinked;
        var type = command.Type.Trim();
        if (!options.Value.Types.Contains(type)) return CaseErrors.TypeNotConfigured(type);
        // Mức ưu tiên ban đầu theo cấu hình; bên xử lý đổi khi tiếp nhận (SLA chỉ bắt đầu khi tiếp nhận).
        var priority = options.Value.PortalDefaultPriority is { Length: > 0 } configured
                       && options.Value.Priorities.Any(p => p.Code == configured)
            ? configured
            : options.Value.Priorities.FirstOrDefault()?.Code;
        if (priority is null) return CaseErrors.PortalPriorityMissing;
        // Số tự sinh: gửi song song từng trùng số (NFR-PERF-001) → "tìm số + lưu" chạy độc quyền theo công ty.
        var item = await serial.RunExclusiveAsync(db, CaseHandlers.NumberLock(currentUser.CompanyId), async () =>
        {
            var created = Case.Create(currentUser.CompanyId, me.CustomerId, null, await CaseHandlers.NextNumberAsync(db, options.Value, Now, cancellationToken), type, priority,
                CaseClassification.Normal);
            db.Cases.Add(created);
            db.CaseActivities.Add(CaseActivity.Create(created.CompanyId, created.Id, CaseActivityType.Submission, CaseActivityVisibility.Public, command.Content, Now));
            await db.SaveChangesAsync(cancellationToken);
            return created;
        }, cancellationToken);
        await notifier.NotifyOwnerOfNewCaseAsync(item, me, cancellationToken); // chốt 2026-11-14: báo người phụ trách khách hàng
        return await DetailAsync(item, me, cancellationToken);
    }

    public async Task<Result<PortalCaseDetailDto>> Handle(AddPortalMessageCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return CaseErrors.PortalNotLinked;
        var item = await Visible(me).FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (item.Status == CaseStatus.Closed) return CaseErrors.PortalCaseNotOpen;
        var type = item.Status switch
        {
            CaseStatus.Draft => CaseActivityType.Submission,
            CaseStatus.Waiting_Info => CaseActivityType.Info_Provided,
            _ => CaseActivityType.Message,
        };
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, type, CaseActivityVisibility.Public, command.Content, Now));
        if (item.Status == CaseStatus.Waiting_Info)
        {
            item.ContinueWork();
            if (await sla.IsPausedAsync(item.Id, cancellationToken)) sla.Record(item, SLAEventType.Resumed, LocalizedText.Encode("Khách hàng đã bổ sung qua cổng"));
        }
        await db.SaveChangesAsync(cancellationToken);
        await NotifyOwnerAsync(item, () => Texts.F("Khách hàng gửi trao đổi mới trong hồ sơ {0}", item.Number), cancellationToken);
        return await DetailAsync(item, me, cancellationToken);
    }

    public async Task<Result<PortalCaseDetailDto>> Handle(UploadPortalAttachmentCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return CaseErrors.PortalNotLinked;
        var item = await Visible(me).AsNoTracking().FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if (item.Status == CaseStatus.Closed) return CaseErrors.PortalCaseNotOpen;
        var fileName = Path.GetFileName(command.FileName.Trim());
        var created = await documents.CreateSystemEvidenceAsync($"Tệp khách hàng gửi – hồ sơ {item.Number}", fileName, command.Content, CaseWorkflow.Type,
            item.Id, cancellationToken);
        if (created.IsFailure) return created.Error;
        db.CaseAttachments.Add(CaseAttachment.Create(item.CompanyId, item.Id, created.Value.Id, fileName, CaseAttachmentVisibility.Public,
            CaseAttachmentOrigin.Requester));
        await db.SaveChangesAsync(cancellationToken);
        await NotifyOwnerAsync(item, () => Texts.F("Khách hàng gửi tệp {0} trong hồ sơ {1}", fileName, item.Number), cancellationToken);
        return await DetailAsync(item, me, cancellationToken);
    }

    public async Task<Result<DocumentFileContent>> Handle(GetPortalAttachmentFileQuery query, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return CaseErrors.PortalNotLinked;
        var attachment = await db.CaseAttachments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == query.Id && a.Visibility == CaseAttachmentVisibility.Public, cancellationToken);
        var item = attachment is null ? null : await Visible(me).AsNoTracking().FirstOrDefaultAsync(c => c.Id == attachment.CaseId, cancellationToken);
        if (attachment is null || item is null) return CommonErrors.NotFound(nameof(CaseAttachment));
        // Cổng EXT không có quyền DOC: CASE kiểm tra hồ sơ thuộc tổ chức và tệp công khai rồi đọc thay; DOC ghi Audit_Log lượt đọc.
        var file = await documents.ReadVersionForSystemAsync(attachment.DocumentVersionId, $"Cổng EXT tải tệp hồ sơ {item.Number}", cancellationToken);
        return file is null ? CommonErrors.NotFound(nameof(CaseAttachment)) : file;
    }

    public async Task<Result<PortalCaseDetailDto>> Handle(RecordPortalFeedbackCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } me) return CaseErrors.PortalNotLinked;
        var item = await Visible(me).AsNoTracking().FirstOrDefaultAsync(c => c.Id == command.Id, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if (item.Status != CaseStatus.Closed) return CaseErrors.CaseNotResolved;
        // Khách hàng đánh giá hài lòng; nhóm nguyên nhân do bên xử lý ghi (FR-CASE-003, FR-CASE-008).
        db.CaseFeedbacks.Add(CaseFeedback.Create(item.CompanyId, item.Id, null, command.Satisfaction, command.Note));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, me, cancellationToken);
    }

    private PortalIdentity? _me;

    private async Task<PortalIdentity?> MeAsync(CancellationToken cancellationToken) =>
        _me ??= await customers.GetPortalIdentityAsync(currentUser.UserId, cancellationToken);

    /// <summary>
    /// Hồ sơ của khách hàng: không gồm hồ sơ nháp do nhân viên đang ghi nhận thay; hồ sơ hạn chế chỉ hồ sơ chính người liên hệ gửi (chốt 2026-11-14).
    /// </summary>
    private IQueryable<Case> Visible(PortalIdentity me) => Visible(db, me);

    internal static IQueryable<Case> Visible(ICasesDbContext db, PortalIdentity me) =>
        db.Cases.Where(c => c.CustomerId == me.CustomerId
                            && (c.Status != CaseStatus.Draft || c.CreatedByUserId == me.UserId)
                            && (c.Classification == CaseClassification.Normal || c.CreatedByUserId == me.UserId));

    private async Task NotifyOwnerAsync(Case item, Func<string> title, CancellationToken cancellationToken)
    {
        if (item.OwnerUserId is not { } owner) return;
        await notifications.PublishAsync(NotificationRequest.Localized([owner], CaseWorkflow.Type, item.Id, title,
            $"Case_Portal:{item.Id:N}:{Now:yyyyMMddHHmmssfff}"), cancellationToken);
    }

    private async Task<PortalCaseDetailDto> DetailAsync(Case item, PortalIdentity me, CancellationToken cancellationToken)
    {
        var activities = await db.CaseActivities.AsNoTracking().Where(a => a.CaseId == item.Id && a.Visibility == CaseActivityVisibility.Public)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.CreatedAt).ToListAsync(cancellationToken);
        var attachments = await db.CaseAttachments.AsNoTracking().Where(a => a.CaseId == item.Id && a.Visibility == CaseAttachmentVisibility.Public)
            .OrderBy(a => a.CreatedAt).ToListAsync(cancellationToken);
        var feedbacks = await db.CaseFeedbacks.AsNoTracking().Where(f => f.CaseId == item.Id).OrderByDescending(f => f.CreatedAt)
            .ToListAsync(cancellationToken);
        var creators = activities.Select(a => a.CreatedByUserId).Concat(attachments.Select(a => a.CreatedByUserId))
            .Concat(feedbacks.Select(f => f.CreatedByUserId)).Where(u => u != null).Select(u => u!.Value).Distinct().ToList();
        // Tên chỉ hiện cho phía khách hàng (người liên hệ); bên xử lý không lộ tên nhân viên trên cổng.
        var contactNames = await customers.GetPortalContactNamesAsync(creators, cancellationToken);
        string? Contact(Guid? user) => user is { } u ? contactNames.GetValueOrDefault(u) : null;

        var feedback = feedbacks.FirstOrDefault(f => Contact(f.CreatedByUserId) is not null);
        return new PortalCaseDetailDto(item.Id, item.Number, item.Type, item.Status.ToString(), item.CreatedAt, item.CreatedByUserId == me.UserId,
            activities.Select(a =>
            {
                var author = Contact(a.CreatedByUserId);
                var fromCustomer = author is not null || a.Type is CaseActivityType.Submission or CaseActivityType.Info_Provided;
                return new PortalActivityDto(a.Id, a.Type.ToString(), a.Content, a.OccurredAt, fromCustomer, author);
            }).ToList(),
            attachments.Select(a => new PortalAttachmentDto(a.Id, a.FileName, a.CreatedAt, a.Origin == CaseAttachmentOrigin.Requester,
                Contact(a.CreatedByUserId))).ToList(),
            item.Status == CaseStatus.Waiting_Info, item.Status != CaseStatus.Closed, item.Status == CaseStatus.Closed,
            feedback is null ? null : new PortalFeedbackDto(feedback.Satisfaction, feedback.Note, feedback.CreatedAt),
            Convert.ToBase64String(item.RowVersion));
    }
}
