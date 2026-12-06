using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.Payroll.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Payroll.Infrastructure;

/// <summary>Worker: nhận sự kiện <see cref="BankTransferOrderPrepared"/> (lease Outbox) và gửi lệnh chi sang ngân hàng – ngoài transaction (quy tắc 8).</summary>
internal sealed class BankTransferOrderPreparedHandler(BankTransferService transfers) : IOutboxMessageHandler
{
    private sealed record Payload(Guid OrderId);

    public string EventType => nameof(BankTransferOrderPrepared);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<Payload>();
        if (data is null) return OutboxHandleResult.Failed;
        return await transfers.SendAsync(data.OrderId, cancellationToken) == BankSendOutcome.NeedsReconciliation
            ? OutboxHandleResult.NeedsReconciliation // không tự gửi lại – BankTransferStatusJob đối soát
            : OutboxHandleResult.Done;
    }
}

/// <summary>
/// Worker: mỗi 5 phút hỏi ngân hàng trạng thái các lệnh chờ duyệt / không rõ kết quả / gửi bị gián đoạn (từng công ty) – chỉ HỎI, không gửi lại.
/// Idempotent: lệnh đã có kết quả cuối không hỏi nữa; hai Worker cùng hỏi thì Row_Version giữ một kết quả.
/// </summary>
internal sealed class BankTransferStatusJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, ILogger<BankTransferStatusJob> logger)
    : IScheduledJob
{
    public string Name => "PAY.BankTransferStatus";

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, _) =>
        {
            var db = scope.ServiceProvider.GetRequiredService<PayrollDbContext>();
            var ids = await db.BankTransferOrders.AsNoTracking()
                .Where(o => o.Status == BankTransferOrderStatus.Pending_Bank_Approval || o.Status == BankTransferOrderStatus.Unknown
                                                                                       || o.Status == BankTransferOrderStatus.Sending)
                .OrderBy(o => o.CheckedAt).Select(o => o.Id).Take(50).ToListAsync(cancellationToken);
            var transfers = scope.ServiceProvider.GetRequiredService<BankTransferService>();
            foreach (var id in ids) await transfers.CheckAsync(id, force: false, cancellationToken);
        }, cancellationToken);
    }
}
