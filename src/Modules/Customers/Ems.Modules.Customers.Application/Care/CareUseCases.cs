using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Customers.Application.Care;

// FR-CRM-003 (gọi, gặp, email, kết quả; chủ trì, thời điểm, việc tiếp theo – UAT-109), FR-CRM-006 (lịch sử email vào đúng hồ sơ – UAT-112),
// FR-CRM-007 (lịch chăm sóc, khảo sát, đầu việc, người chịu trách nhiệm, kết quả phản hồi – UAT-113), UI-CRM-03.

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListInteractionsQuery(Guid CustomerId, DateTimeOffset? From, DateTimeOffset? To) : IQuery<IReadOnlyList<InteractionViewDto>>;

/// <summary>Ghi tương tác đã diễn ra; chủ trì = người ghi. Việc tiếp theo (nếu cần) thành việc chăm sóc.</summary>
[RequirePermission(CustomerPermissions.InteractionRecord)]
public sealed record RecordInteractionCommand(Guid CustomerId, Guid? ContactId, string Type, DateTimeOffset OccurredAt, string? Result,
    NextActionRequest? NextAction) : ICommand<InteractionRecordedDto>;

/// <summary>Lịch chăm sóc: việc của mình (mặc định) hoặc theo khách hàng; quá hạn = Open và Due_At đã qua.</summary>
[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListCareTasksQuery(Guid? CustomerId, Guid? OwnerUserId, CustomerCareTaskStatus? Status, DateTimeOffset? DueBefore)
    : IQuery<IReadOnlyList<CustomerCareTaskViewDto>>;

[RequirePermission(CustomerPermissions.CareTaskManage)]
public sealed record CreateCareTaskCommand(Guid CustomerId, string Title, Guid OwnerEmployeeId, DateTimeOffset DueAt) : ICommand<CustomerCareTaskDto>;

[RequirePermission(CustomerPermissions.CareTaskManage)]
public sealed record UpdateCareTaskCommand(Guid Id, byte[] RowVersion, string Title, Guid OwnerEmployeeId, DateTimeOffset DueAt) : ICommand<CustomerCareTaskDto>;

/// <summary>Hoàn thành bằng tương tác kết quả phản hồi (người chịu trách nhiệm, hoặc người cập nhật hồ sơ khách hàng theo phạm vi).</summary>
[RequirePermission(CustomerPermissions.InteractionRecord)]
public sealed record CompleteCareTaskCommand(Guid Id, byte[] RowVersion, Guid? ContactId, string Type, DateTimeOffset OccurredAt, string Result,
    NextActionRequest? NextAction) : ICommand<InteractionRecordedDto>;

[RequirePermission(CustomerPermissions.CareTaskManage)]
public sealed record CancelCareTaskCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<CustomerCareTaskDto>;

internal sealed class RecordInteractionValidator : AbstractValidator<RecordInteractionCommand>
{
    public RecordInteractionValidator()
    {
        RuleFor(x => x.CustomerId).RequiredId();
        RuleFor(x => x.Type).IsEnumName(typeof(InteractionType), caseSensitive: true).WithMessage(_ => Texts.T("Call, Meeting, Email hoặc Survey."));
        RuleFor(x => x.NextAction!.Title).RequiredText(300).When(x => x.NextAction is not null);
        RuleFor(x => x.NextAction!.OwnerEmployeeId).RequiredId().When(x => x.NextAction is not null);
    }
}

internal sealed class CompleteCareTaskValidator : AbstractValidator<CompleteCareTaskCommand>
{
    public CompleteCareTaskValidator()
    {
        RuleFor(x => x.Type).IsEnumName(typeof(InteractionType), caseSensitive: true).WithMessage(_ => Texts.T("Call, Meeting, Email hoặc Survey."));
        RuleFor(x => x.Result).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage(_ => Texts.T("Ghi kết quả phản hồi (FR-CRM-007)."));
        RuleFor(x => x.NextAction!.Title).RequiredText(300).When(x => x.NextAction is not null);
        RuleFor(x => x.NextAction!.OwnerEmployeeId).RequiredId().When(x => x.NextAction is not null);
    }
}

internal sealed class CreateCareTaskValidator : AbstractValidator<CreateCareTaskCommand>
{
    public CreateCareTaskValidator()
    {
        RuleFor(x => x.Title).RequiredText(300);
        RuleFor(x => x.OwnerEmployeeId).RequiredId();
    }
}

internal sealed class UpdateCareTaskValidator : AbstractValidator<UpdateCareTaskCommand>
{
    public UpdateCareTaskValidator()
    {
        RuleFor(x => x.Title).RequiredText(300);
        RuleFor(x => x.OwnerEmployeeId).RequiredId();
    }
}

internal sealed class CancelCareTaskValidator : AbstractValidator<CancelCareTaskCommand>
{
    public CancelCareTaskValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class CareHandlers(ICustomersDbContext db, ICurrentUser currentUser, CustomerAccess access, TimeProvider clock) :
    IQueryHandler<ListInteractionsQuery, IReadOnlyList<InteractionViewDto>>,
    ICommandHandler<RecordInteractionCommand, InteractionRecordedDto>,
    IQueryHandler<ListCareTasksQuery, IReadOnlyList<CustomerCareTaskViewDto>>,
    ICommandHandler<CreateCareTaskCommand, CustomerCareTaskDto>,
    ICommandHandler<UpdateCareTaskCommand, CustomerCareTaskDto>,
    ICommandHandler<CompleteCareTaskCommand, InteractionRecordedDto>,
    ICommandHandler<CancelCareTaskCommand, CustomerCareTaskDto>
{
    public async Task<Result<IReadOnlyList<InteractionViewDto>>> Handle(ListInteractionsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(db, CustomerPermissions.CustomerRead, query.CustomerId, cancellationToken)
            || !await db.Customers.AnyAsync(c => c.Id == query.CustomerId, cancellationToken))
            return CommonErrors.NotFound(nameof(Customer));
        var items = await db.Interactions.AsNoTracking().Where(i => i.CustomerId == query.CustomerId)
            .WhereIf(query.From is not null, i => i.OccurredAt >= query.From)
            .WhereIf(query.To is not null, i => i.OccurredAt < query.To)
            .OrderByDescending(i => i.OccurredAt).ToListAsync(cancellationToken);
        // FR-CRM-003: chủ trì = người ghi (Created_By).
        var hosts = await access.NamesAsync(items.Where(i => i.CreatedByUserId != null).Select(i => i.CreatedByUserId!.Value), cancellationToken);
        return items.Select(i => new InteractionViewDto(i.ToDto(), i.CreatedByUserId,
            i.CreatedByUserId is { } host ? hosts.GetValueOrDefault(host)?.Name : null)).ToList();
    }

    public async Task<Result<InteractionRecordedDto>> Handle(RecordInteractionCommand command, CancellationToken cancellationToken)
    {
        var customer = await ActiveCustomerAsync(command.CustomerId, CustomerPermissions.InteractionRecord, cancellationToken);
        if (customer.IsFailure) return customer.Error;
        return await RecordAsync(customer.Value, command.ContactId, command.Type, command.OccurredAt, command.Result, command.NextAction, null,
            cancellationToken);
    }

    public async Task<Result<IReadOnlyList<CustomerCareTaskViewDto>>> Handle(ListCareTasksQuery query, CancellationToken cancellationToken)
    {
        var ids = (await access.CustomerIdsAsync(db, CustomerPermissions.CustomerRead, cancellationToken))?.ToList();
        // Không lọc khách hàng/người phụ trách: lịch chăm sóc của chính mình.
        var owner = query.CustomerId is null && query.OwnerUserId is null ? currentUser.UserId : query.OwnerUserId;
        var tasks = await db.CustomerCareTasks.AsNoTracking()
            .WhereIf(ids is not null, t => ids!.Contains(t.CustomerId) || t.OwnerUserId == currentUser.UserId)
            .WhereIf(query.CustomerId is not null, t => t.CustomerId == query.CustomerId)
            .WhereIf(owner is not null, t => t.OwnerUserId == owner)
            .WhereIf(query.Status is not null, t => t.Status == query.Status)
            .WhereIf(query.DueBefore is not null, t => t.DueAt < query.DueBefore)
            .OrderBy(t => t.DueAt).Take(1000).Select(CustomerCareTaskMappings.Projection).ToListAsync(cancellationToken);
        var owners = await access.NamesAsync(tasks.Select(t => t.OwnerUserId), cancellationToken);
        return tasks.Select(t => new CustomerCareTaskViewDto(t, owners.GetValueOrDefault(t.OwnerUserId)?.Name,
            owners.GetValueOrDefault(t.OwnerUserId)?.EmployeeId)).ToList();
    }

    public async Task<Result<CustomerCareTaskDto>> Handle(CreateCareTaskCommand command, CancellationToken cancellationToken)
    {
        var customer = await ActiveCustomerAsync(command.CustomerId, CustomerPermissions.CareTaskManage, cancellationToken);
        if (customer.IsFailure) return customer.Error;
        var owner = await access.OwnerOfEmployeeAsync(command.OwnerEmployeeId, "ownerEmployeeId", cancellationToken);
        if (owner.IsFailure) return owner.Error;
        var task = CustomerCareTask.Create(currentUser.CompanyId, customer.Value.Id, null, command.Title, owner.Value, command.DueAt);
        db.CustomerCareTasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);
        return task.ToDto();
    }

    public async Task<Result<CustomerCareTaskDto>> Handle(UpdateCareTaskCommand command, CancellationToken cancellationToken)
    {
        var task = await TaskInScopeAsync(command.Id, CustomerPermissions.CareTaskManage, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(CustomerCareTask));
        var version = db.CheckAndTrackVersion(task, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var owner = await access.OwnerOfEmployeeAsync(command.OwnerEmployeeId, "ownerEmployeeId", cancellationToken);
        if (owner.IsFailure) return owner.Error;
        if (command.DueAt != task.DueAt)
            db.RecordAccess("Customer_Care_Task", task.Id, "Reschedule", new { from = task.DueAt, to = command.DueAt });
        task.Reschedule(command.Title, owner.Value, command.DueAt);
        await db.SaveChangesAsync(cancellationToken);
        return task.ToDto();
    }

    public async Task<Result<InteractionRecordedDto>> Handle(CompleteCareTaskCommand command, CancellationToken cancellationToken)
    {
        var task = await db.CustomerCareTasks.FirstOrDefaultAsync(t => t.Id == command.Id, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(CustomerCareTask));
        // FR-CRM-007: người chịu trách nhiệm ghi kết quả; người cập nhật hồ sơ khách hàng (theo phạm vi) cũng được.
        if (task.OwnerUserId != currentUser.UserId && !await access.CanAccessAsync(db, CustomerPermissions.CustomerUpdate, task.CustomerId, cancellationToken))
            return CustomerErrors.NotCareTaskOwner;
        var version = db.CheckAndTrackVersion(task, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!task.IsOpen) return CustomerErrors.CareTaskNotOpen;
        var customer = await db.Customers.AsNoTracking().FirstAsync(c => c.Id == task.CustomerId, cancellationToken);
        if (!customer.IsActive) return CustomerErrors.CustomerNotActive;
        return await RecordAsync(customer, command.ContactId, command.Type, command.OccurredAt, command.Result, command.NextAction, task, cancellationToken);
    }

    public async Task<Result<CustomerCareTaskDto>> Handle(CancelCareTaskCommand command, CancellationToken cancellationToken)
    {
        var task = await TaskInScopeAsync(command.Id, CustomerPermissions.CareTaskManage, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(CustomerCareTask));
        var version = db.CheckAndTrackVersion(task, command.RowVersion);
        if (version.IsFailure) return version.Error;
        task.Cancel();
        db.RecordAccess("Customer_Care_Task", task.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return task.ToDto();
    }

    private async Task<Result<InteractionRecordedDto>> RecordAsync(Customer customer, Guid? contactId, string type, DateTimeOffset occurredAt, string? result,
        NextActionRequest? next, CustomerCareTask? completing, CancellationToken cancellationToken)
    {
        if (occurredAt > clock.GetUtcNow()) return CustomerErrors.OccurredInFuture;
        if (contactId is { } id)
        {
            var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (contact is null || contact.PartnerId != customer.PartnerId) return CustomerErrors.ContactNotOfCustomer;
            if (!contact.IsActive) return CustomerErrors.ContactInactive;
        }
        Guid? nextOwner = null;
        if (next is not null)
        {
            var resolved = await access.OwnerOfEmployeeAsync(next.OwnerEmployeeId, "nextAction.ownerEmployeeId", cancellationToken);
            if (resolved.IsFailure) return resolved.Error;
            nextOwner = resolved.Value;
        }

        var interaction = Interaction.Create(currentUser.CompanyId, customer.Id, contactId, null, Enum.Parse<InteractionType>(type), occurredAt, result);
        db.Interactions.Add(interaction);
        completing?.Complete(interaction.Id);
        CustomerCareTask? nextTask = null;
        if (next is not null)
        {
            nextTask = CustomerCareTask.Create(currentUser.CompanyId, customer.Id, interaction.Id, next.Title, nextOwner!.Value, next.DueAt);
            db.CustomerCareTasks.Add(nextTask);
        }
        await db.SaveChangesAsync(cancellationToken);
        return new InteractionRecordedDto(interaction.ToDto(), interaction.CreatedByUserId, nextTask?.ToDto());
    }

    private async Task<Result<Customer>> ActiveCustomerAsync(Guid customerId, string permission, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);
        if (customer is null || !await access.CanAccessAsync(db, permission, customer.Id, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(Customer), "customerId");
        return customer.IsActive ? customer : CustomerErrors.CustomerNotActive;
    }

    private async Task<CustomerCareTask?> TaskInScopeAsync(Guid id, string permission, CancellationToken cancellationToken)
    {
        var task = await db.CustomerCareTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        return task is not null && await access.CanAccessAsync(db, permission, task.CustomerId, cancellationToken) ? task : null;
    }
}

/// <summary>
/// FR-CRM-006 (chốt 2026-11-12): thư EML tới người liên hệ được nhà cung cấp nhận → tương tác Email gắn Email_Message_ID vào hồ sơ khách hàng của đối tác
/// (bỏ qua hồ sơ đã hợp nhất). Idempotent theo thư (Outbox có thể giao lại; unique Email_Message_ID).
/// </summary>
internal sealed class ContactEmailListener(ICustomersDbContext db, ILogger<ContactEmailListener> logger) : IContactEmailListener
{
    public async Task OnAcceptedAsync(ContactEmailAccepted accepted, CancellationToken cancellationToken = default)
    {
        if (await db.Interactions.AnyAsync(i => i.EmailMessageId == accepted.EmailMessageId, cancellationToken)) return;
        var contact = await db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == accepted.ContactId, cancellationToken);
        var customer = contact is null ? null
            : await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.PartnerId == contact.PartnerId && c.Status != CustomerStatus.Merged,
                cancellationToken);
        if (contact is null || customer is null)
        {
            logger.LogWarning("Thư {MessageId} tới người liên hệ {ContactId} không có hồ sơ khách hàng để ghi tương tác.", accepted.EmailMessageId,
                accepted.ContactId);
            return;
        }
        var subject = accepted.Subject.Length > 500 ? accepted.Subject[..500] : accepted.Subject;
        db.Interactions.Add(Interaction.Create(customer.CompanyId, customer.Id, contact.Id, accepted.EmailMessageId, InteractionType.Email,
            accepted.AcceptedAt, $"Email đã được nhà cung cấp nhận: {subject}"));
        await db.SaveChangesAsync(cancellationToken);
    }
}
