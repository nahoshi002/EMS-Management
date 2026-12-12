using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Risks.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Cases.Application.Processing;

// FR-CASE-001..007 (UAT-115..121), SQ10, AC07, WF07, API-CASE-01..05, 07, 08 – chốt 2026-11-12.

[RequirePermission(CasePermissions.CaseRead)]
/// <summary>Search: theo số hồ sơ hoặc mã/tên khách hàng.</summary>
public sealed record ListCasesQuery(PageRequest Page, CaseStatus? Status, string? Type, string? Priority, bool Mine, string? Search = null, bool OpenOnly = false)
    : IQuery<PagedResult<CaseListItemDto>>
{
    /// <summary>Hồ sơ đang mở (chưa giải quyết xong) – dùng chung cho thẻ trang chủ CASE.Open và tham số Open_Only của danh sách.</summary>
    public static readonly CaseStatus[] OpenStatuses = [CaseStatus.Received, CaseStatus.In_Progress, CaseStatus.Waiting_Info, CaseStatus.Pending_Approval];
}

[RequirePermission(CasePermissions.CaseRead)]
public sealed record GetCaseQuery(Guid Id) : IQuery<CaseDetailDto>;

/// <summary>API-CASE-02: hồ sơ nháp – nội bộ (người gửi = nhân viên gắn tài khoản) hoặc bên ngoài ghi nhận thay khách hàng.</summary>
[RequirePermission(CasePermissions.CaseRead)]
public sealed record CreateCaseCommand(Guid? CustomerId, string Type, string Priority, string? Classification, string Content) : ICommand<CaseDetailDto>;

[RequirePermission(CasePermissions.CaseRead)]
public sealed record UpdateCaseDraftCommand(Guid Id, byte[] RowVersion, string Type, string Priority, string? Classification, string? Content)
    : ICommand<CaseDetailDto>;

/// <summary>Gửi/tiếp nhận hồ sơ nháp: bắt đầu tính SLA theo chính sách của mức ưu tiên.</summary>
[RequirePermission(CasePermissions.CaseRead)]
public sealed record ReceiveCaseCommand(Guid Id, byte[] RowVersion, string? Type = null, string? Priority = null, string? Classification = null)
    : ICommand<CaseDetailDto>;

[RequirePermission(CasePermissions.CaseProcess)]
public sealed record ClassifyCaseCommand(Guid Id, byte[] RowVersion, string Type, string Priority, string Classification, string? Reason)
    : ICommand<CaseDetailDto>;

[RequirePermission(CasePermissions.CaseProcess)]
public sealed record AssignCaseCommand(Guid Id, byte[] RowVersion, Guid OwnerEmployeeId, string? Reason) : ICommand<CaseDetailDto>;

[RequirePermission(CasePermissions.CaseProcess)]
public sealed record AddCaseParticipantCommand(Guid CaseId, Guid EmployeeId) : ICommand<CaseDetailDto>;

[RequirePermission(CasePermissions.CaseProcess)]
public sealed record RemoveCaseParticipantCommand(Guid Id) : ICommand<CaseDetailDto>;

/// <summary>FR-CASE-005: trao đổi công khai (Message) hoặc ghi chú nội bộ (Note).</summary>
[RequirePermission(CasePermissions.CaseProcess)]
public sealed record AddCaseActivityCommand(Guid CaseId, string Type, string Content) : ICommand<CaseDetailDto>;

/// <summary>Yêu cầu bổ sung: chờ người gửi; dừng SLA nếu chính sách cho phép trạng thái Waiting_Info (lý do = nội dung yêu cầu).</summary>
[RequirePermission(CasePermissions.CaseProcess)]
public sealed record RequestCaseInfoCommand(Guid Id, byte[] RowVersion, string Content) : ICommand<CaseDetailDto>;

/// <summary>Gửi bổ sung: người gửi (nội bộ) hoặc nhân viên ghi thay khách hàng; hồ sơ đang chờ → tiếp tục xử lý, SLA chạy lại.</summary>
[RequirePermission(CasePermissions.CaseRead)]
public sealed record SupplementCaseCommand(Guid Id, byte[] RowVersion, string Content) : ICommand<CaseDetailDto>;

/// <summary>Tiếp tục xử lý không chờ bổ sung nữa (lý do).</summary>
[RequirePermission(CasePermissions.CaseProcess)]
public sealed record ContinueCaseCommand(Guid Id, byte[] RowVersion, string Content) : ICommand<CaseDetailDto>;

/// <summary>API-CASE-05: trình kết quả xử lý qua SYS (202) – If-Match (quy tắc 9, rà soát 2026-12-11 B6).</summary>
[RequirePermission(CasePermissions.CaseSubmit)]
public sealed record SubmitCaseResolutionCommand(Guid Id, byte[] RowVersion, string Content) : ICommand<WorkflowInstanceDto>;

/// <summary>API-CASE-07: đóng theo kết quả đã duyệt kèm phản hồi công khai.</summary>
[RequirePermission(CasePermissions.CaseClose)]
public sealed record CloseCaseCommand(Guid Id, byte[] RowVersion, string Content) : ICommand<CloseCaseResultDto>;

/// <summary>API-CASE-08: mở lại cùng hồ sơ có lý do, giữ lịch sử.</summary>
[RequirePermission(CasePermissions.CaseClose)]
public sealed record ReopenCaseCommand(Guid Id, byte[] RowVersion, string Content) : ICommand<CaseDetailDto>;

[RequirePermission(CasePermissions.CaseProcess)]
public sealed record AddCaseLinkCommand(Guid CaseId, string SourceType, Guid SourceId, string Role) : ICommand<CaseDetailDto>;

[RequirePermission(CasePermissions.CaseProcess)]
public sealed record RemoveCaseLinkCommand(Guid Id) : ICommand<CaseDetailDto>;

/// <summary>FR-CASE-008: nguyên nhân, mức hài lòng – người gửi (nội bộ) hoặc người đóng hồ sơ, sau khi đóng.</summary>
[RequirePermission(CasePermissions.CaseRead)]
public sealed record RecordCaseFeedbackCommand(Guid CaseId, string? CauseCategory, int? Satisfaction, string? Note) : ICommand<CaseDetailDto>;

/// <summary>Tải tệp vào hồ sơ chưa đóng: người gửi (luôn công khai) hoặc bên xử lý (công khai hoặc nội bộ). DOC tạo văn bản chứng từ liên kết hồ sơ.</summary>
[RequirePermission(CasePermissions.CaseRead)]
public sealed record UploadCaseAttachmentCommand(Guid CaseId, string FileName, Stream Content, string? Visibility) : ICommand<CaseDetailDto>;

/// <summary>Tải tệp của hồ sơ: người xem được hồ sơ; tệp nội bộ cần quyền xem ghi chú nội bộ, người gửi không thấy.</summary>
[RequirePermission(CasePermissions.CaseRead)]
public sealed record GetCaseAttachmentFileQuery(Guid Id) : IQuery<DocumentFileContent>;

internal sealed class CreateCaseValidator : AbstractValidator<CreateCaseCommand>
{
    public CreateCaseValidator()
    {
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.Priority).RequiredText(30);
        RuleFor(x => x.Classification).IsEnumName(typeof(CaseClassification), caseSensitive: true).When(x => x.Classification is not null);
        RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập nội dung hồ sơ."));
    }
}

internal sealed class ReceiveCaseValidator : AbstractValidator<ReceiveCaseCommand>
{
    public ReceiveCaseValidator()
    {
        RuleFor(x => x.Type).MaximumLength(50);
        RuleFor(x => x.Priority).MaximumLength(30);
        RuleFor(x => x.Classification).IsEnumName(typeof(CaseClassification), caseSensitive: true).When(x => x.Classification is not null);
    }
}

internal sealed class UploadAttachmentValidator : AbstractValidator<UploadCaseAttachmentCommand>
{
    public UploadAttachmentValidator()
    {
        RuleFor(x => x.FileName).Must(n => !string.IsNullOrWhiteSpace(Path.GetFileName(n))).WithMessage(_ => Texts.T("Thiếu tên tệp."));
        RuleFor(x => x.Content).NotNull().Must(s => s.CanRead && s.CanSeek).WithMessage(_ => Texts.T("Nội dung tệp không đọc được."));
        RuleFor(x => x.Visibility).IsEnumName(typeof(CaseAttachmentVisibility), caseSensitive: true).When(x => x.Visibility is not null);
    }
}

internal sealed class ClassifyCaseValidator : AbstractValidator<ClassifyCaseCommand>
{
    public ClassifyCaseValidator()
    {
        RuleFor(x => x.Type).RequiredText(50);
        RuleFor(x => x.Priority).RequiredText(30);
        RuleFor(x => x.Classification).IsEnumName(typeof(CaseClassification), caseSensitive: true);
        RuleFor(x => x.Reason).MaximumLength(1000);
    }
}

internal sealed class TextCommandValidator : AbstractValidator<RequestCaseInfoCommand>
{
    public TextCommandValidator() => RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập nội dung."));
}

internal sealed class SupplementValidator : AbstractValidator<SupplementCaseCommand>
{
    public SupplementValidator() => RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập nội dung bổ sung."));
}

internal sealed class ContinueValidator : AbstractValidator<ContinueCaseCommand>
{
    public ContinueValidator() => RuleFor(x => x.Content).RequiredText(1000);
}

internal sealed class SubmitResolutionValidator : AbstractValidator<SubmitCaseResolutionCommand>
{
    public SubmitResolutionValidator() => RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập kết quả xử lý."));
}

internal sealed class CloseCaseValidator : AbstractValidator<CloseCaseCommand>
{
    public CloseCaseValidator() => RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập nội dung phản hồi."));
}

internal sealed class ReopenCaseValidator : AbstractValidator<ReopenCaseCommand>
{
    public ReopenCaseValidator() => RuleFor(x => x.Content).RequiredText(1000);
}

internal sealed class AddActivityValidator : AbstractValidator<AddCaseActivityCommand>
{
    public AddActivityValidator()
    {
        RuleFor(x => x.Type).Must(t => t is "Message" or "Note").WithMessage(_ => Texts.T("Message (công khai) hoặc Note (nội bộ)."));
        RuleFor(x => x.Content).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage(_ => Texts.T("Nhập nội dung."));
    }
}

internal sealed class AddLinkValidator : AbstractValidator<AddCaseLinkCommand>
{
    public AddLinkValidator()
    {
        RuleFor(x => x.SourceType).RequiredText(80);
        RuleFor(x => x.SourceId).RequiredId();
        RuleFor(x => x.Role).IsEnumName(typeof(CaseLinkRole), caseSensitive: true);
    }
}

internal sealed class CaseHandlers(
    ICasesDbContext db,
    ICurrentUser currentUser,
    ISerialNumberLock serial,
    CaseAccess access,
    SlaService sla,
    IOptions<CaseOptions> options,
    ICustomerModuleApi customers,
    IWorkflowModuleApi workflow,
    INotificationPublisher notifications,
    IEmailDraftFactory emails,
    IEnumerable<IResourceAccessProvider> sources,
    IRiskModuleApi risks,
    IDocumentsModuleApi documents,
    Portal.PortalNotifier notifier,
    IModuleTransaction transaction,
    TimeProvider clock) :
    IQueryHandler<ListCasesQuery, PagedResult<CaseListItemDto>>,
    IQueryHandler<GetCaseQuery, CaseDetailDto>,
    ICommandHandler<CreateCaseCommand, CaseDetailDto>,
    ICommandHandler<UpdateCaseDraftCommand, CaseDetailDto>,
    ICommandHandler<ReceiveCaseCommand, CaseDetailDto>,
    ICommandHandler<ClassifyCaseCommand, CaseDetailDto>,
    ICommandHandler<AssignCaseCommand, CaseDetailDto>,
    ICommandHandler<AddCaseParticipantCommand, CaseDetailDto>,
    ICommandHandler<RemoveCaseParticipantCommand, CaseDetailDto>,
    ICommandHandler<AddCaseActivityCommand, CaseDetailDto>,
    ICommandHandler<RequestCaseInfoCommand, CaseDetailDto>,
    ICommandHandler<SupplementCaseCommand, CaseDetailDto>,
    ICommandHandler<ContinueCaseCommand, CaseDetailDto>,
    ICommandHandler<SubmitCaseResolutionCommand, WorkflowInstanceDto>,
    ICommandHandler<CloseCaseCommand, CloseCaseResultDto>,
    ICommandHandler<ReopenCaseCommand, CaseDetailDto>,
    ICommandHandler<AddCaseLinkCommand, CaseDetailDto>,
    ICommandHandler<RemoveCaseLinkCommand, CaseDetailDto>,
    ICommandHandler<RecordCaseFeedbackCommand, CaseDetailDto>,
    ICommandHandler<UploadCaseAttachmentCommand, CaseDetailDto>,
    IQueryHandler<GetCaseAttachmentFileQuery, DocumentFileContent>
{
    private static readonly SortMap<Case> Sort = new SortMap<Case>().Add("number", c => c.Number).Add("priority", c => c.Priority)
        .Add("createdAt", c => c.CreatedAt).Default("-createdAt");

    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Result<PagedResult<CaseListItemDto>>> Handle(ListCasesQuery query, CancellationToken cancellationToken)
    {
        var me = currentUser.UserId;
        var search = query.Search?.Trim();
        var matchedCustomers = string.IsNullOrEmpty(search) ? null : await customers.FindCustomerIdsAsync(search, 500, cancellationToken);
        var page = await (await access.VisibleAsync(db, CasePermissions.CaseRead, cancellationToken)).AsNoTracking()
            .WhereIf(matchedCustomers is not null,
                c => c.Number.Contains(search!) || (c.CustomerId != null && matchedCustomers!.Contains(c.CustomerId.Value)))
            .WhereIf(query.Status is not null, c => c.Status == query.Status)
            .WhereIf(query.OpenOnly, c => ListCasesQuery.OpenStatuses.Contains(c.Status))
            .WhereIf(!string.IsNullOrWhiteSpace(query.Type), c => c.Type == query.Type)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Priority), c => c.Priority == query.Priority)
            .WhereIf(query.Mine, c => c.OwnerUserId == me) // UI-CASE-02 hàng đợi của tôi
            .ToPageAsync(query.Page, Sort, CaseMappings.Projection, cancellationToken);
        if (page.IsFailure) return page.Error;
        var owners = await access.NamesAsync(page.Value.Items.Where(c => c.OwnerUserId != null).Select(c => c.OwnerUserId!.Value), cancellationToken);
        var customerNames = await customers.GetCustomersAsync(page.Value.Items.Where(c => c.CustomerId != null).Select(c => c.CustomerId!.Value).ToList(),
            cancellationToken);
        return new PagedResult<CaseListItemDto>(page.Value.Items.Select(c => new CaseListItemDto(c,
                c.OwnerUserId is { } owner ? owners.GetValueOrDefault(owner)?.Name : null,
                c.CustomerId is { } customer ? customerNames.GetValueOrDefault(customer)?.Name : null)).ToList(),
            page.Value.PageNumber, page.Value.PageSize, page.Value.TotalCount) { Fields = page.Value.Fields };
    }

    public async Task<Result<CaseDetailDto>> Handle(GetCaseQuery query, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseRead, query.Id, false, cancellationToken);
        return item is null ? CommonErrors.NotFound(nameof(Case)) : await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(CreateCaseCommand command, CancellationToken cancellationToken)
    {
        var catalog = CheckCatalog(command.Type, command.Priority);
        if (catalog.IsFailure) return catalog.Error;
        Guid? employee = null;
        if (command.CustomerId is { } customerId)
        {
            // Bên ngoài: nhân viên ghi nhận thay khách hàng (chốt 2026-11-12).
            if (!await access.HasAsync(CasePermissions.CaseReceive, cancellationToken)) return Error.Forbidden("FORBIDDEN", "Cần quyền ghi nhận hồ sơ bên ngoài.");
            var customer = await customers.GetCustomerAsync(customerId, cancellationToken);
            if (customer is null) return CommonErrors.ReferenceNotFound("Customer", "customerId");
            if (!customer.IsActive) return CaseErrors.CustomerNotActive;
        }
        else
        {
            if (!await access.HasAsync(CasePermissions.CaseCreate, cancellationToken)) return Error.Forbidden("FORBIDDEN", "Cần quyền gửi hồ sơ.");
            employee = await access.MyEmployeeAsync(cancellationToken);
            if (employee is null) return CaseErrors.NoLinkedEmployee;
        }
        // Số tự sinh: lập song song từng trùng số (phát hiện khi kiểm thử tải NFR-PERF-001) → "tìm số + lưu" chạy độc quyền theo công ty.
        var item = await serial.RunExclusiveAsync(db, CaseHandlers.NumberLock(currentUser.CompanyId), async () =>
        {
            var created = Case.Create(currentUser.CompanyId, command.CustomerId, employee, await NextNumberAsync(cancellationToken), command.Type, command.Priority,
                command.Classification is null ? CaseClassification.Normal : Enum.Parse<CaseClassification>(command.Classification));
            db.Cases.Add(created);
            db.CaseActivities.Add(CaseActivity.Create(created.CompanyId, created.Id, CaseActivityType.Submission, CaseActivityVisibility.Public, command.Content, Now));
            await db.SaveChangesAsync(cancellationToken);
            return created;
        }, cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(UpdateCaseDraftCommand command, CancellationToken cancellationToken)
    {
        var loaded = await CreatorDraftAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var catalog = CheckCatalog(command.Type, command.Priority);
        if (catalog.IsFailure) return catalog.Error;
        var item = loaded.Value;
        item.Classify(command.Type, command.Priority, command.Classification is null ? item.Classification : Enum.Parse<CaseClassification>(command.Classification));
        if (!string.IsNullOrWhiteSpace(command.Content))
            db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Submission, CaseActivityVisibility.Public, command.Content, Now));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(ReceiveCaseCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseRead, command.Id, true, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        // Người lập gửi hồ sơ nháp của mình; hồ sơ khách hàng tự gửi qua cổng EXT do người có quyền ghi nhận hồ sơ bên ngoài tiếp nhận (chốt 2026-11-14).
        if (item.CreatedByUserId != currentUser.UserId
            && !(item.CustomerId is not null && await access.HasAsync(CasePermissions.CaseReceive, cancellationToken)
                 && await PortalContactNameAsync(item.CreatedByUserId, cancellationToken) is not null))
            return CaseErrors.NotReceivable;
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!item.IsDraft) return CaseErrors.CaseNotDraft;
        if (command.Type is not null || command.Priority is not null || command.Classification is not null)
        {
            var type = command.Type ?? item.Type;
            var priority = command.Priority ?? item.Priority;
            var catalog = CheckCatalog(type, priority);
            if (catalog.IsFailure) return catalog.Error;
            item.Classify(type.Trim(), priority.Trim(),
                command.Classification is null ? item.Classification : Enum.Parse<CaseClassification>(command.Classification));
        }
        var policy = await sla.PolicyForPriorityAsync(item.Priority, cancellationToken);
        item.Receive(policy?.Id);
        sla.Record(item, SLAEventType.Started, null);
        await db.SaveChangesAsync(cancellationToken);
        await AcknowledgeReceiptAsync(item, cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    /// <summary>
    /// B11 (SQ10 "xác nhận tiếp nhận"): báo người gửi qua kênh sẵn có, sau khi đã lưu (không gọi ra ngoài trong giao dịch – quy tắc 8).
    /// Nội bộ → thông báo EMS cho nhân viên gửi (trừ khi chính họ bấm tiếp nhận); cổng EXT → thông báo cổng + email hệ thống tới người liên hệ đã gửi.
    /// Hồ sơ khách hàng do nhân viên ghi nhận thay (không qua cổng) không tự gửi email – email tới khách hàng đi theo đợt EML có duyệt.
    /// </summary>
    private async Task AcknowledgeReceiptAsync(Case item, CancellationToken cancellationToken)
    {
        if (item.EmployeeId is { } employee)
        {
            if (await access.UserOfEmployeeAsync(employee, cancellationToken) is { } requester && requester != currentUser.UserId)
                await notifications.PublishAsync(NotificationRequest.Localized([requester], CaseWorkflow.Type, item.Id,
                    () => Texts.F("Hồ sơ {0} đã được tiếp nhận", item.Number), $"Case_Received:{item.Id:N}"), cancellationToken);
            return;
        }
        await notifier.NotifyCustomerAsync(item, Portal.PortalEvent.Received,
            Texts.F("Hồ sơ {0} đã được tiếp nhận và đang chờ xử lý theo thời hạn của đơn vị.", item.Number), cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(ClassifyCaseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await WorkingAsync(command.Id, command.RowVersion, CasePermissions.CaseProcess, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var item = loaded.Value;
        var catalog = CheckCatalog(command.Type, command.Priority);
        if (catalog.IsFailure) return catalog.Error;
        if (string.IsNullOrWhiteSpace(command.Reason)) return CaseErrors.ReasonRequired;
        var before = (item.Type, item.Priority, item.Classification);
        item.Classify(command.Type, command.Priority, Enum.Parse<CaseClassification>(command.Classification));
        if (before.Priority != item.Priority)
        {
            // FR-CASE-004: đổi ưu tiên có lịch sử; chính sách theo ưu tiên mới áp dụng từ thời điểm đổi (BR-CASE-01 – không viết lại sự kiện cũ).
            sla.Record(item, SLAEventType.Priority_Changed, $"{before.Priority} → {item.Priority}: {command.Reason!.Trim()}");
            var policy = await sla.PolicyForPriorityAsync(item.Priority, cancellationToken);
            if (policy is not null && policy.Id != item.SLAPolicyId)
            {
                if (item.SLAPolicyId is null) sla.Record(item, SLAEventType.Started, LocalizedText.Encode("Áp chính sách SLA theo ưu tiên mới"), policy.Id);
                else sla.Record(item, SLAEventType.Policy_Changed, LocalizedText.Encode("Chính sách {0} v{1}", policy.Code, policy.VersionNumber), policy.Id);
                item.ChangePolicy(policy.Id);
            }
        }
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Classification, CaseActivityVisibility.Internal,
            LocalizedText.Encode("{0}/{1}/{2} → {3}/{4}/{5}. Lý do: {6}", before.Type, before.Priority, before.Classification, item.Type, item.Priority,
                item.Classification, command.Reason!.Trim()), Now));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(AssignCaseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await WorkingAsync(command.Id, command.RowVersion, CasePermissions.CaseProcess, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var item = loaded.Value;
        var resolved = await access.ResolveEmployeeUserAsync(command.OwnerEmployeeId, "ownerEmployeeId", cancellationToken);
        if (resolved.IsFailure) return resolved.Error;
        var owner = resolved.Value;
        // FR-CASE-003: đổi chủ trì lưu lý do.
        if (item.OwnerUserId is { } previous && previous != owner && string.IsNullOrWhiteSpace(command.Reason)) return CaseErrors.ReasonRequired;
        var names = await access.NamesAsync([owner, item.OwnerUserId ?? Guid.Empty], cancellationToken);
        string Name(Guid id) => names.GetValueOrDefault(id)?.Name ?? Texts.T("(tài khoản không xác định)");
        var text = item.OwnerUserId is not { } old ? LocalizedText.Encode("Giao chủ trì {0}", Name(owner))
            : LocalizedText.Encode("Đổi chủ trì {0} → {1}. Lý do: {2}", Name(old), Name(owner), command.Reason?.Trim());
        item.Assign(owner);
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Assignment, CaseActivityVisibility.Internal, text, Now));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(AddCaseParticipantCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseProcess, command.CaseId, false, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if (!item.IsWorking) return CaseErrors.CaseNotWorking;
        var resolved = await access.ResolveEmployeeUserAsync(command.EmployeeId, "employeeId", cancellationToken);
        if (resolved.IsFailure) return resolved.Error;
        var userId = resolved.Value;
        if (await db.CaseParticipants.AnyAsync(p => p.CaseId == item.Id && p.UserId == userId && p.Status == CaseParticipantStatus.Active,
                cancellationToken))
            return CaseErrors.ParticipantExists;
        db.CaseParticipants.Add(CaseParticipant.Create(item.CompanyId, item.Id, userId));
        var participantName = (await access.NamesAsync([userId], cancellationToken)).GetValueOrDefault(userId)?.Name ?? Texts.T("(tài khoản không xác định)");
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Assignment, CaseActivityVisibility.Internal,
            LocalizedText.Encode("Thêm người phối hợp {0}", participantName), Now));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(RemoveCaseParticipantCommand command, CancellationToken cancellationToken)
    {
        var participant = await db.CaseParticipants.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        var item = participant is null ? null : await access.FindAsync(db, CasePermissions.CaseProcess, participant.CaseId, false, cancellationToken);
        if (participant is null || item is null) return CommonErrors.NotFound(nameof(CaseParticipant));
        participant.Remove();
        // Rà soát hiển thị 2026-12-10: ghi tên người (trước đây ghi mã tài khoản).
        var removedName = (await access.NamesAsync([participant.UserId], cancellationToken)).GetValueOrDefault(participant.UserId)?.Name
                          ?? Texts.T("(tài khoản không xác định)");
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Assignment, CaseActivityVisibility.Internal,
            LocalizedText.Encode("Gỡ người phối hợp {0}", removedName), Now));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(AddCaseActivityCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseProcess, command.CaseId, false, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if (!item.IsOpen) return CaseErrors.CaseClosed;
        var isPublic = command.Type == "Message";
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, isPublic ? CaseActivityType.Message : CaseActivityType.Note,
            isPublic ? CaseActivityVisibility.Public : CaseActivityVisibility.Internal, command.Content, Now));
        var staffMessage = isPublic && !(await access.InvolvementAsync(db, item, cancellationToken)).IsRequester;
        if (staffMessage) await sla.RecordFirstResponseAsync(item, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (staffMessage) await notifier.NotifyCustomerAsync(item, Portal.PortalEvent.Message, command.Content, cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(RequestCaseInfoCommand command, CancellationToken cancellationToken)
    {
        var loaded = await WorkingAsync(command.Id, command.RowVersion, CasePermissions.CaseProcess, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var item = loaded.Value;
        item.RequestInfo();
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Info_Request, CaseActivityVisibility.Public, command.Content, Now));
        await sla.RecordFirstResponseAsync(item, cancellationToken);
        // FR-CASE-004, AC07: chỉ dừng khi chính sách cho phép trạng thái chờ bổ sung và có lý do.
        if (item.SLAPolicyId is { } policyId && (await db.SLAPolicies.AsNoTracking().FirstAsync(p => p.Id == policyId, cancellationToken))
                .AllowsPause(CaseStatus.Waiting_Info))
            sla.Record(item, SLAEventType.Paused, command.Content.Trim().Length > 1000 ? command.Content.Trim()[..1000] : command.Content.Trim());
        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifyCustomerAsync(item, Portal.PortalEvent.InfoRequested, command.Content, cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(SupplementCaseCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseRead, command.Id, true, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        var involvement = await access.InvolvementAsync(db, item, cancellationToken);
        // Người gửi nội bộ tự bổ sung; hồ sơ bên ngoài do nhân viên xử lý ghi thay khách hàng.
        var allowed = involvement.IsRequester
                      || (item.CustomerId is not null && await access.FindAsync(db, CasePermissions.CaseProcess, item.Id, false, cancellationToken) is not null);
        if (!allowed) return CaseErrors.NotRequester;
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!item.IsWorking) return CaseErrors.CaseNotWorking;
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Info_Provided, CaseActivityVisibility.Public, command.Content, Now));
        if (item.Status == CaseStatus.Waiting_Info) await ContinueAsync(item, LocalizedText.Encode("Người gửi đã bổ sung"), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(ContinueCaseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await WorkingAsync(command.Id, command.RowVersion, CasePermissions.CaseProcess, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var item = loaded.Value;
        if (item.Status != CaseStatus.Waiting_Info) return CaseErrors.CaseNotWorking;
        await ContinueAsync(item, command.Content, cancellationToken);
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Note, CaseActivityVisibility.Internal,
            LocalizedText.Encode("Tiếp tục xử lý: {0}", command.Content.Trim()), Now));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitCaseResolutionCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseSubmit, command.Id, true, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if ((await access.InvolvementAsync(db, item, cancellationToken)).IsRequester) return CaseErrors.RequesterCannotDecide; // FR-CASE-003
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (item.Status != CaseStatus.In_Progress) return CaseErrors.CaseNotWorking;
        item.SubmitResolution();
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Resolution, CaseActivityVisibility.Internal, command.Content, Now));
        // B2 (SQ00): lưu hồ sơ + tạo quy trình SYS trong CÙNG một giao dịch – SYS lỗi thì hồ sơ không kẹt Chờ duyệt (không còn bù trừ sau lưu).
        return await transaction.SaveAndRunAsync(db, () => workflow.SubmitAsync(CaseWorkflow.Type, item.Id, cancellationToken), cancellationToken);
    }

    public async Task<Result<CloseCaseResultDto>> Handle(CloseCaseCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseClose, command.Id, true, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if ((await access.InvolvementAsync(db, item, cancellationToken)).IsRequester) return CaseErrors.RequesterCannotDecide;
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (item.Status != CaseStatus.Resolved) return CaseErrors.CaseNotResolved; // chỉ đóng theo kết quả đã duyệt (API-CASE-07)
        item.Close();
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Response, CaseActivityVisibility.Public, command.Content, Now));
        await sla.RecordFirstResponseAsync(item, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        // Phản hồi kết quả (SQ10 "thông báo kết quả"): nội bộ → thông báo cho người gửi; bên ngoài → đợt email nháp EML (chốt, duyệt, gửi theo FR-EML).
        Guid? campaign = null;
        string? note = null;
        // Chương trình chăm sóc "hỏi thăm sau khi đóng hồ sơ" (chốt 2026-11-14): B4 – qua Outbox (sự kiện CaseClosedForCustomer ghi cùng giao dịch đóng).
        if (item.EmployeeId is { } employee && await access.UserOfEmployeeAsync(employee, cancellationToken) is { } requester)
        {
            await notifications.PublishAsync(NotificationRequest.Localized([requester], CaseWorkflow.Type, item.Id, () => Texts.F("Hồ sơ {0} đã có kết quả xử lý", item.Number),
                $"Case_Closed:{item.Id:N}:{Now:yyyyMMddHHmmss}"), cancellationToken);
            note = Texts.T("Đã gửi thông báo cho người gửi.");
        }
        else if (await notifier.NotifyCustomerAsync(item, Portal.PortalEvent.Closed, command.Content, cancellationToken))
            note = Texts.T("Đã gửi email phản hồi tới người liên hệ đã gửi hồ sơ qua cổng.");
        else if (item.CustomerId is { } customerId)
        {
            var draft = await emails.CreateCustomerDraftAsync($"Phản hồi hồ sơ {item.Number}",
                $"<p>{System.Net.WebUtility.HtmlEncode(command.Content.Trim())}</p>", [customerId], cancellationToken);
            if (draft.IsSuccess && draft.Value.Included > 0)
            {
                campaign = draft.Value.CampaignId;
                note = Texts.T("Đã lập đợt email nháp tới người liên hệ của khách hàng: chốt, trình duyệt và xếp lịch gửi ở EML.");
            }
            else note = draft.IsFailure ? Texts.F("Chưa lập được email phản hồi ({0}) – gửi qua EML thủ công.", draft.Error.Code)
                : Texts.T("Khách hàng chưa có người liên hệ có email.");
        }
        return new CloseCaseResultDto(await DetailAsync(item, cancellationToken), campaign, note);
    }

    public async Task<Result<CaseDetailDto>> Handle(ReopenCaseCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseClose, command.Id, true, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        var version = db.CheckAndTrackVersion(item, command.RowVersion);
        if (version.IsFailure) return version.Error;
        item.Reopen();
        db.CaseActivities.Add(CaseActivity.Create(item.CompanyId, item.Id, CaseActivityType.Reopen, CaseActivityVisibility.Public, command.Content, Now));
        sla.Record(item, SLAEventType.Reopened, command.Content.Trim().Length > 1000 ? command.Content.Trim()[..1000] : command.Content.Trim());
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(AddCaseLinkCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseProcess, command.CaseId, false, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        var type = command.SourceType.Trim();
        var provider = sources.FirstOrDefault(p => string.Equals(p.ResourceType, type, StringComparison.Ordinal));
        if (provider is null || type == CaseWorkflow.Type) return CaseErrors.SourceTypeNotSupported(type);
        // Quy tắc 11: liên kết đa loại – kiểm tra tồn tại và quyền xem ở phân hệ nguồn.
        if (!await provider.ExistsAsync(command.SourceId, cancellationToken) || !await provider.CanReadAsync(command.SourceId, cancellationToken))
            return CommonErrors.ReferenceNotFound(type, "sourceId");
        if (await db.CaseLinks.AnyAsync(l => l.CaseId == item.Id && l.SourceType == type && l.SourceId == command.SourceId && l.Status == CaseLinkStatus.Active,
                cancellationToken))
            return CaseErrors.LinkExists;
        var role = Enum.Parse<CaseLinkRole>(command.Role);
        if (role == CaseLinkRole.Origin)
        {
            // FR-CASE-007, UAT-121: một yêu cầu nguồn không thành hai hồ sơ độc lập tính SLA.
            var other = await (from l in db.CaseLinks.AsNoTracking()
                               join c in db.Cases.AsNoTracking() on l.CaseId equals c.Id
                               where l.SourceType == type && l.SourceId == command.SourceId && l.Role == CaseLinkRole.Origin
                                     && l.Status == CaseLinkStatus.Active && c.Status != CaseStatus.Closed && c.Id != item.Id
                               select c.Number).FirstOrDefaultAsync(cancellationToken);
            if (other is not null) return CaseErrors.SourceAlreadyOpen(other);
        }
        db.CaseLinks.Add(CaseLink.Create(item.CompanyId, item.Id, type, command.SourceId, role));
        var tracked = await db.Cases.FirstAsync(c => c.Id == item.Id, cancellationToken);
        db.LockForUpdate(tracked); // hai lệnh liên kết cùng nguồn song song: tuần tự hóa
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(RemoveCaseLinkCommand command, CancellationToken cancellationToken)
    {
        var link = await db.CaseLinks.FirstOrDefaultAsync(l => l.Id == command.Id, cancellationToken);
        var item = link is null ? null : await access.FindAsync(db, CasePermissions.CaseProcess, link.CaseId, false, cancellationToken);
        if (link is null || item is null) return CommonErrors.NotFound(nameof(CaseLink));
        link.Remove();
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(RecordCaseFeedbackCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseRead, command.CaseId, false, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if (item.Status != CaseStatus.Closed) return CaseErrors.CaseNotResolved;
        var involvement = await access.InvolvementAsync(db, item, cancellationToken);
        var staff = await access.FindAsync(db, CasePermissions.CaseClose, item.Id, false, cancellationToken) is not null;
        if (!involvement.IsRequester && !staff) return CaseErrors.NotRequester;
        if (command.CauseCategory is { } cause && !options.Value.CauseCategories.Contains(cause.Trim())) return CaseErrors.CauseNotConfigured(cause);
        // Người gửi đánh giá hài lòng; nhóm nguyên nhân do bên xử lý ghi – người gửi không tự kết luận nguyên nhân hồ sơ của mình (FR-CASE-003).
        if (involvement.IsRequester && command.CauseCategory is not null) return CaseErrors.RequesterCannotDecide;
        db.CaseFeedbacks.Add(CaseFeedback.Create(item.CompanyId, item.Id, command.CauseCategory?.Trim(), command.Satisfaction, command.Note));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<CaseDetailDto>> Handle(UploadCaseAttachmentCommand command, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseRead, command.CaseId, false, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if (item.Status == CaseStatus.Closed) return CaseErrors.CaseClosed;
        var involvement = await access.InvolvementAsync(db, item, cancellationToken);
        CaseAttachmentOrigin origin;
        CaseAttachmentVisibility visibility;
        if (involvement.IsRequester)
        {
            if (command.Visibility is not null && command.Visibility != nameof(CaseAttachmentVisibility.Public)) return CaseErrors.RequesterFileInternal;
            (origin, visibility) = (CaseAttachmentOrigin.Requester, CaseAttachmentVisibility.Public);
        }
        else
        {
            // Bên xử lý (hồ sơ trong phạm vi xử lý); người lập ghi nhận thay khách hàng được tải tệp vào hồ sơ nháp của mình.
            var handler = await access.FindAsync(db, CasePermissions.CaseProcess, item.Id, false, cancellationToken) is not null
                          || (item.IsDraft && involvement.IsCreator);
            if (!handler) return CaseErrors.NotRequester;
            origin = CaseAttachmentOrigin.Handler;
            visibility = command.Visibility is null ? CaseAttachmentVisibility.Public : Enum.Parse<CaseAttachmentVisibility>(command.Visibility);
        }
        var fileName = Path.GetFileName(command.FileName.Trim());
        var created = await documents.CreateSystemEvidenceAsync($"Tệp hồ sơ {item.Number}", fileName, command.Content, CaseWorkflow.Type, item.Id,
            cancellationToken);
        if (created.IsFailure) return created.Error;
        db.CaseAttachments.Add(CaseAttachment.Create(item.CompanyId, item.Id, created.Value.Id, fileName, visibility, origin));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(item, cancellationToken);
    }

    public async Task<Result<DocumentFileContent>> Handle(GetCaseAttachmentFileQuery query, CancellationToken cancellationToken)
    {
        var attachment = await db.CaseAttachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == query.Id, cancellationToken);
        var item = attachment is null ? null : await access.FindAsync(db, CasePermissions.CaseRead, attachment.CaseId, false, cancellationToken);
        if (attachment is null || item is null) return CommonErrors.NotFound(nameof(CaseAttachment));
        if (!attachment.IsPublic)
        {
            // FR-CASE-005: tệp nội bộ như ghi chú nội bộ – người gửi không thấy, bên xử lý cần quyền riêng.
            if ((await access.InvolvementAsync(db, item, cancellationToken)).IsRequester || !await access.CanReadInternalAsync(cancellationToken))
                return CommonErrors.NotFound(nameof(CaseAttachment));
        }
        // Đọc thay người dùng sau khi CASE kiểm tra quyền xem hồ sơ; DOC ghi Audit_Log lượt đọc.
        var file = await documents.ReadVersionForSystemAsync(attachment.DocumentVersionId, $"CASE tải tệp hồ sơ {item.Number}", cancellationToken);
        return file is null ? CommonErrors.NotFound(nameof(CaseAttachment)) : file;
    }

    /// <summary>Tên người liên hệ nếu tài khoản là tài khoản cổng EXT (hồ sơ khách hàng tự gửi).</summary>
    private async Task<string?> PortalContactNameAsync(Guid? userId, CancellationToken cancellationToken) =>
        userId is { } id ? (await customers.GetPortalContactNamesAsync([id], cancellationToken)).GetValueOrDefault(id) : null;

    private async Task ContinueAsync(Case item, string reason, CancellationToken cancellationToken)
    {
        item.ContinueWork();
        if (await sla.IsPausedAsync(item.Id, cancellationToken)) sla.Record(item, SLAEventType.Resumed, reason.Trim().Length > 1000 ? reason.Trim()[..1000] : reason.Trim());
    }

    private Result CheckCatalog(string type, string priority)
    {
        if (!options.Value.Types.Contains(type.Trim())) return CaseErrors.TypeNotConfigured(type);
        if (options.Value.Priorities.All(p => p.Code != priority.Trim())) return CaseErrors.PriorityNotConfigured(priority);
        return Result.Success();
    }

    /// <summary>Hồ sơ nháp của chính người lập (người gửi nội bộ hoặc nhân viên ghi nhận bên ngoài).</summary>
    private async Task<Result<Case>> CreatorDraftAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, CasePermissions.CaseRead, id, true, cancellationToken);
        if (item is null || item.CreatedByUserId != currentUser.UserId) return CommonErrors.NotFound(nameof(Case));
        var version = db.CheckAndTrackVersion(item, rowVersion);
        if (version.IsFailure) return version.Error;
        return item.IsDraft ? item : CaseErrors.CaseNotDraft;
    }

    private async Task<Result<Case>> WorkingAsync(Guid id, byte[] rowVersion, string permission, CancellationToken cancellationToken)
    {
        var item = await access.FindAsync(db, permission, id, true, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        var version = db.CheckAndTrackVersion(item, rowVersion);
        if (version.IsFailure) return version.Error;
        return item.IsWorking ? item : CaseErrors.CaseNotWorking;
    }

    private Task<string> NextNumberAsync(CancellationToken cancellationToken) => NextNumberAsync(db, options.Value, Now, cancellationToken);

    internal static string NumberLock(Guid companyId) => $"CASE-NUMBER:{companyId:N}";

    /// <summary>Số hồ sơ tự sinh {Prefix}-{yyyyMMdd}-{nnnn}: sau số lớn nhất trong ngày; nơi gọi chạy trong ISerialNumberLock để không trùng khi lập song song.</summary>
    internal static async Task<string> NextNumberAsync(ICasesDbContext db, CaseOptions options, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var prefix = $"{options.NumberPrefix}-{EmsTime.ToLocalDate(now):yyyyMMdd}-";
        var numbers = await db.Cases.AsNoTracking().Where(c => c.Number.StartsWith(prefix)).Select(c => c.Number).ToListAsync(cancellationToken);
        return $"{prefix}{SequenceNumbers.Next(numbers, prefix):0000}";
    }

    private async Task<CaseDetailDto> DetailAsync(Case item, CancellationToken cancellationToken)
    {
        var involvement = await access.InvolvementAsync(db, item, cancellationToken);
        // Người gửi chỉ thấy phần công khai của hồ sơ mình (FR-CASE-005, SQ10); ghi chú nội bộ cần quyền riêng.
        var requesterView = involvement.IsRequester;
        var internalAllowed = !requesterView && await access.CanReadInternalAsync(cancellationToken);
        var activities = await db.CaseActivities.AsNoTracking().Where(a => a.CaseId == item.Id)
            .Where(a => internalAllowed || a.Visibility == CaseActivityVisibility.Public)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.CreatedAt).Select(CaseActivityMappings.Projection).ToListAsync(cancellationToken);
        activities = activities.Select(a => a with { Content = LocalizedText.Render(a.Content)! }).ToList(); // đa ngôn ngữ (ADR-0013)
        var participants = requesterView ? []
            : await db.CaseParticipants.AsNoTracking().Where(p => p.CaseId == item.Id).Select(CaseParticipantMappings.Projection).ToListAsync(cancellationToken);
        var links = requesterView ? []
            : await db.CaseLinks.AsNoTracking().Where(l => l.CaseId == item.Id).Select(CaseLinkMappings.Projection).ToListAsync(cancellationToken);
        var feedback = await db.CaseFeedbacks.AsNoTracking().Where(f => f.CaseId == item.Id).OrderByDescending(f => f.CreatedAt)
            .Select(CaseFeedbackMappings.Projection).FirstOrDefaultAsync(cancellationToken);
        CaseSlaDto? slaDto = null;
        if ((await sla.ComputeAsync([item.Id], cancellationToken)).TryGetValue(item.Id, out var computed))
        {
            var f = computed.Figures;
            var policy = await db.SLAPolicies.AsNoTracking().FirstAsync(p => p.Id == f.PolicyId, cancellationToken);
            slaDto = new CaseSlaDto(policy.Id, policy.Code, policy.VersionNumber, f.ResponseTargetMinutes, f.ResolutionTargetMinutes, f.ElapsedMinutes,
                f.PausedMinutes, f.ResponseMinutes, f.ResolutionMinutes, f.Running, f.Paused, f.ResponseDueAt, f.ResolutionDueAt, f.ResponseBreached,
                f.ResolutionBreached, requesterView ? [] : computed.Events.Select(e => e.ToDto()).Select(dto => dto with { Reason = LocalizedText.Render(dto.Reason) }).ToList());
        }
        // FR-CASE-007, SQ10, AC07: sự cố và hành động khắc phục lập từ hồ sơ – thông tin nội bộ, người gửi không thấy.
        IReadOnlyList<CaseIncidentView> incidents = requesterView ? []
            : (await risks.GetCaseIncidentsAsync(item.Id, cancellationToken)).Select(i => new CaseIncidentView(i.IncidentId, i.Status, i.OccurredAt,
                i.Actions.Select(a => new CaseActionView(a.Id, a.Title, a.Status, a.DueDate, a.OwnerUserId, a.Overdue)).ToList())).ToList();
        var people = await access.NamesAsync(participants.Select(p => p.UserId).Concat(incidents.SelectMany(i => i.Actions).Select(a => a.OwnerUserId))
            .Append(item.OwnerUserId ?? Guid.Empty), cancellationToken);
        var attachments = await db.CaseAttachments.AsNoTracking().Where(a => a.CaseId == item.Id)
            .Where(a => internalAllowed || a.Visibility == CaseAttachmentVisibility.Public)
            .OrderBy(a => a.CreatedAt).Select(CaseAttachmentMappings.Projection).ToListAsync(cancellationToken);

        // Trao đổi do người gửi viết: nhân viên tự gửi (tài khoản của nhân viên) hoặc người liên hệ qua cổng EXT.
        var authors = await db.CaseActivities.AsNoTracking().Where(a => a.CaseId == item.Id && a.Visibility == CaseActivityVisibility.Public)
            .Select(a => new { a.Id, a.CreatedByUserId }).ToListAsync(cancellationToken);
        var requesterUsers = new HashSet<Guid>();
        IReadOnlyDictionary<Guid, string> portalNames = new Dictionary<Guid, string>();
        if (item.EmployeeId is { } requesterEmployee && await access.UserOfEmployeeAsync(requesterEmployee, cancellationToken) is { } requesterUser)
            requesterUsers.Add(requesterUser);
        if (item.CustomerId is not null)
        {
            portalNames = await customers.GetPortalContactNamesAsync(
                authors.Where(a => a.CreatedByUserId != null).Select(a => a.CreatedByUserId!.Value).Append(item.CreatedByUserId ?? Guid.Empty).ToList(),
                cancellationToken);
            requesterUsers.UnionWith(portalNames.Keys);
        }
        var portalContact = item.CreatedByUserId is { } creator ? portalNames.GetValueOrDefault(creator) : null;

        return new CaseDetailDto(item.ToDto(), requesterView, await access.LeadDepartmentAsync(item.OwnerUserId, cancellationToken), activities,
            participants, links, slaDto, feedback, incidents, people.ToDictionary(p => p.Key, p => p.Value.Name),
            item.OwnerUserId is { } ownerId ? people.GetValueOrDefault(ownerId)?.EmployeeId : null,
            item.CustomerId is { } customerId ? (await customers.GetCustomerAsync(customerId, cancellationToken))?.Name : null,
            attachments, authors.Where(a => a.CreatedByUserId is { } u && requesterUsers.Contains(u)).Select(a => a.Id).ToList(),
            portalContact is not null, portalContact);
    }
}

/// <summary>
/// Kết quả xử lý là hồ sơ nguồn quy trình duyệt (Resource_Type = "Case", API-CASE-05, SQ10 – chốt 2026-11-12): duyệt → Resolved (SLA Resolved);
/// từ chối/trả/hủy → tiếp tục xử lý. Phiên bản hồ sơ = mã băm kết quả trình gần nhất; người lập = chủ trì.
/// </summary>
internal sealed class CaseWorkflow(ICasesDbContext db, SlaService sla, ILogger<CaseWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Case";

    public string ResourceType => Type;

    private async Task<string?> VersionAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var resolution = await db.CaseActivities.AsNoTracking().Where(a => a.CaseId == caseId && a.Type == CaseActivityType.Resolution)
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        return resolution is null ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{resolution.Id:N}|{resolution.Content}")));
    }

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var item = await db.Cases.AsNoTracking().FirstOrDefaultAsync(c => c.Id == resourceId, cancellationToken);
        if (item is null) return CommonErrors.NotFound(nameof(Case));
        if (item.Status != CaseStatus.Pending_Approval) return CaseErrors.CaseNotWorking;
        return new WorkflowResourceSnapshot((await VersionAsync(item.Id, cancellationToken))!, item.OwnerUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var item = await db.Cases.FirstOrDefaultAsync(c => c.Id == completion.ResourceId, cancellationToken);
        if (item is null || item.Status != CaseStatus.Pending_Approval) return; // đã xử lý
        if (completion.Outcome == WorkflowOutcome.Approved && await VersionAsync(item.Id, cancellationToken) == completion.ResourceVersion)
        {
            item.Resolve();
            sla.Record(item, SLAEventType.Resolved, null);
        }
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Kết quả hồ sơ {CaseId} đổi sau khi trình (quy trình {InstanceId}): tiếp tục xử lý.", item.Id, completion.InstanceId);
            item.ContinueWork();
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
