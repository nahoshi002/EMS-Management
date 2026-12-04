using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Integration;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Platform.Application.Integration;

// BR-INT-01 Nhận lại sự kiện: cặp hệ thống nguồn và mã sự kiện duy nhất; lỗi đưa vào đối soát trước nạp lại;
// không tạo giao dịch nội bộ thứ hai. NFR-INT-001: mỗi giao dịch có mã nguồn, trạng thái, thử lại; lỗi có danh sách xử lý.
// NV-05 (hệ thống ngoài cụ thể) chưa chốt: chưa có đầu nối thật; phân hệ cài IIntegrationInboundHandler khi chốt.

internal static class PayloadHash
{
    public static string Of(string raw) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
}

/// <summary>Nhận một sự kiện từ hệ thống ngoài (tài khoản dịch vụ).</summary>
[RequirePermission(PlatformPermissions.Integration.Receive)]
public sealed record ReceiveIntegrationMessageCommand(string SystemCode, string ExternalEventId, string MessageType, JsonElement Payload)
    : ICommand<IntegrationReceiptDto>;

/// <summary>Danh sách cần xử lý (mặc định Needs_Reconciliation) – NFR-INT-001 "lỗi có danh sách xử lý".</summary>
[RequirePermission(PlatformPermissions.Integration.Read)]
public sealed record ListIntegrationMessagesQuery(
    PageRequest Page, IntegrationMessageStatus? Status, string? SystemCode, IntegrationMessageDirection? Direction, string? ExternalEventId,
    string? Search = null, bool NeedsAttention = false)
    : IQuery<PagedResult<IntegrationMessageDto>>;

[RequirePermission(PlatformPermissions.Integration.Reconcile)]
public sealed record ReconcileIntegrationMessageCommand(Guid Id, byte[] RowVersion, bool AllowRetry, string Reason) : ICommand<IntegrationMessageDto>;

internal sealed class ReceiveIntegrationMessageValidator : AbstractValidator<ReceiveIntegrationMessageCommand>
{
    public ReceiveIntegrationMessageValidator()
    {
        RuleFor(x => x.SystemCode).RequiredText(100);
        RuleFor(x => x.ExternalEventId).RequiredText(200);
        RuleFor(x => x.MessageType).RequiredText(100);
        RuleFor(x => x.Payload.ValueKind).NotEqual(JsonValueKind.Undefined).WithMessage(_ => Texts.T("Thiếu payload."));
    }
}

internal sealed class ReconcileIntegrationMessageValidator : AbstractValidator<ReconcileIntegrationMessageCommand>
{
    public ReconcileIntegrationMessageValidator() => RuleFor(x => x.Reason).Reason(1000);
}

internal sealed class IntegrationHandlers(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    IEnumerable<IIntegrationInboundHandler> inbound,
    ILogger<IntegrationHandlers> logger,
    TimeProvider clock) :
    ICommandHandler<ReceiveIntegrationMessageCommand, IntegrationReceiptDto>,
    IQueryHandler<ListIntegrationMessagesQuery, PagedResult<IntegrationMessageDto>>,
    ICommandHandler<ReconcileIntegrationMessageCommand, IntegrationMessageDto>
{
    private static readonly SortMap<IntegrationMessage> Sort = new SortMap<IntegrationMessage>()
        .Add("createdAt", m => m.CreatedAt).Add("updatedAt", m => m.UpdatedAt).Add("systemCode", m => m.SystemCode)
        .Default("-createdAt");

    public async Task<Result<IntegrationReceiptDto>> Handle(ReceiveIntegrationMessageCommand command, CancellationToken cancellationToken)
    {
        var system = command.SystemCode.Trim();
        var eventId = command.ExternalEventId.Trim();
        var handler = inbound.FirstOrDefault(h => h.SystemCode == system);
        if (handler is null) return PlatformErrors.IntegrationSystemNotSupported(system);

        var hash = PayloadHash.Of(command.Payload.GetRawText());
        var message = await db.IntegrationMessages.FirstOrDefaultAsync(m => m.SystemCode == system && m.ExternalEventId == eventId, cancellationToken);

        if (message is not null)
        {
            var sameContent = string.Equals(message.PayloadHash, hash, StringComparison.OrdinalIgnoreCase);
            if (!sameContent)
            {
                // Cùng mã, khác nội dung: không xử lý. Bản đã xử lý giữ nguyên (giao dịch nội bộ đã có); còn lại đưa vào đối soát.
                if (message.Status != IntegrationMessageStatus.Processed && message.Status != IntegrationMessageStatus.Resolved)
                    message.MarkForReconciliation();
                db.RecordAccess("Integration_Message", message.Id, "Payload_Conflict", new { receivedHash = hash, recordedHash = message.PayloadHash });
                await db.SaveChangesAsync(cancellationToken);
                return PlatformErrors.IntegrationPayloadConflict;
            }

            switch (message.Status)
            {
                case IntegrationMessageStatus.Processed:
                    return new IntegrationReceiptDto(message.ToDto(), Duplicate: true); // BR-INT-01: không tạo giao dịch thứ hai
                case IntegrationMessageStatus.Processing:
                    return PlatformErrors.IntegrationInProgress;
                case IntegrationMessageStatus.Needs_Reconciliation:
                    return PlatformErrors.IntegrationNeedsReconciliation;
                case IntegrationMessageStatus.Resolved:
                    return PlatformErrors.IntegrationClosed;
            }

            message.Retry(hash); // Retry_Allowed → Processing, Retry_Count + 1
        }
        else
        {
            message = IntegrationMessage.Start(currentUser.CompanyId, system, eventId, IntegrationMessageDirection.Inbound, hash);
            db.IntegrationMessages.Add(message);
        }

        // Ghi sổ (Processing) trước khi xử lý: hai lần gửi song song cùng mã → trùng khóa / 412, chỉ một lần được xử lý.
        await db.SaveChangesAsync(cancellationToken);

        Result outcome;
        try
        {
            outcome = await handler.HandleAsync(eventId, command.MessageType.Trim(), command.Payload, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Lỗi xử lý sự kiện {System}/{EventId}.", system, eventId);
            outcome = Error.Failure("INTEGRATION_HANDLER_FAILED", "Lỗi khi xử lý sự kiện; đã đưa vào đối soát.");
        }

        if (outcome.IsSuccess)
        {
            message.MarkProcessed();
        }
        else
        {
            message.MarkForReconciliation();
            db.RecordAccess("Integration_Message", message.Id, "Processing_Failed",
                new { errorCode = outcome.Error.Code, message = outcome.Error.Message });
        }
        await db.SaveChangesAsync(cancellationToken);

        if (outcome.IsFailure) return outcome.Error;
        return new IntegrationReceiptDto(message.ToDto(), Duplicate: false);
    }

    public async Task<Result<PagedResult<IntegrationMessageDto>>> Handle(ListIntegrationMessagesQuery query, CancellationToken cancellationToken) =>
        await db.IntegrationMessages.AsNoTracking()
            .WhereIf(query.NeedsAttention, m => m.Status == IntegrationMessageStatus.Needs_Reconciliation || m.Status == IntegrationMessageStatus.Retry_Allowed)
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), m => m.SystemCode.Contains(query.Search!.Trim()) || m.ExternalEventId.Contains(query.Search!.Trim()))
            .WhereIf(query.Status.HasValue, m => m.Status == query.Status)
            .WhereIf(!string.IsNullOrWhiteSpace(query.SystemCode), m => m.SystemCode == query.SystemCode)
            .WhereIf(query.Direction.HasValue, m => m.Direction == query.Direction)
            .WhereIf(!string.IsNullOrWhiteSpace(query.ExternalEventId), m => m.ExternalEventId == query.ExternalEventId)
            .ToPageAsync(query.Page, Sort, IntegrationMessageMappings.Projection, cancellationToken);

    /// <summary>Đối soát có lý do: cho phép nạp/gửi lại hoặc đóng. Lý do ghi Audit_Log.</summary>
    public async Task<Result<IntegrationMessageDto>> Handle(ReconcileIntegrationMessageCommand command, CancellationToken cancellationToken)
    {
        var message = await db.IntegrationMessages.FirstOrDefaultAsync(m => m.Id == command.Id, cancellationToken);
        if (message is null) return CommonErrors.NotFound(nameof(IntegrationMessage));
        var version = db.CheckAndTrackVersion(message, command.RowVersion);
        if (version.IsFailure) return version.Error;

        // Dòng kẹt Processing (tiến trình dừng giữa chừng, người gọi hủy…) quá hạn: kết quả chưa rõ → đưa vào đối soát (BR-INT-01).
        if (message.Status == IntegrationMessageStatus.Processing)
        {
            if (!message.IsStaleProcessing(clock.GetUtcNow())) return PlatformErrors.IntegrationInProgress;
            message.MarkForReconciliation();
        }
        if (command.AllowRetry) message.AllowRetry();
        else message.Resolve();
        db.RecordAccess("Integration_Message", message.Id, command.AllowRetry ? "Reconcile_Allow_Retry" : "Reconcile_Resolve",
            new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return message.ToDto();
    }
}

/// <summary>Sổ gửi tích hợp cho phân hệ nghiệp vụ (chiều Outbound) – xem <see cref="IIntegrationLedger"/>.</summary>
internal sealed class IntegrationLedger(IPlatformDbContext db, ICurrentUser currentUser) : IIntegrationLedger
{
    public async Task<Result<OutboundTicket>> BeginOutboundAsync(string systemCode, string externalEventId, string payloadHash,
        CancellationToken cancellationToken = default)
    {
        var message = await db.IntegrationMessages.FirstOrDefaultAsync(
            m => m.SystemCode == systemCode && m.ExternalEventId == externalEventId, cancellationToken);
        if (message is not null)
        {
            if (!string.Equals(message.PayloadHash, payloadHash, StringComparison.OrdinalIgnoreCase)) return PlatformErrors.IntegrationPayloadConflict;
            switch (message.Status)
            {
                case IntegrationMessageStatus.Processed:
                    return new OutboundTicket(message.Id, AlreadyProcessed: true); // đã gửi thành công: không gửi lần hai (FR-FIN-007)
                case IntegrationMessageStatus.Processing:
                    return PlatformErrors.IntegrationInProgress;
                case IntegrationMessageStatus.Needs_Reconciliation:
                    return PlatformErrors.IntegrationNeedsReconciliation; // kết quả chưa rõ: không tự gửi lại
                case IntegrationMessageStatus.Resolved:
                    return PlatformErrors.IntegrationClosed;
            }
            message.Retry(payloadHash);
        }
        else
        {
            message = IntegrationMessage.Start(currentUser.CompanyId, systemCode, externalEventId, IntegrationMessageDirection.Outbound, payloadHash);
            db.IntegrationMessages.Add(message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return new OutboundTicket(message.Id, AlreadyProcessed: false);
    }

    public async Task<Result> CompleteOutboundAsync(Guid messageId, OutboundOutcome outcome, string? detail, CancellationToken cancellationToken = default)
    {
        var message = await db.IntegrationMessages.FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken);
        if (message is null) return CommonErrors.NotFound(nameof(IntegrationMessage));

        if (outcome == OutboundOutcome.Succeeded)
        {
            message.MarkProcessed();
        }
        else
        {
            message.MarkForReconciliation();
            db.RecordAccess("Integration_Message", message.Id, outcome == OutboundOutcome.Unknown ? "Outbound_Unknown" : "Outbound_Failed",
                new { detail });
        }
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
