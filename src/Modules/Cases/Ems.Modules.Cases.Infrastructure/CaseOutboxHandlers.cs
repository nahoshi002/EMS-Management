using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Cases.Domain;
using Ems.Modules.Customers.Contracts;

namespace Ems.Modules.Cases.Infrastructure;

/// <summary>
/// B4 (rà soát 2026-12-11): Worker nhận <see cref="CaseClosedForCustomer"/> (ghi Outbox cùng giao dịch đóng hồ sơ – SQ00) và kích hoạt chương trình
/// chăm sóc "hỏi thăm sau khi đóng hồ sơ" ở CRM. CRM chống trùng theo hồ sơ nên xử lý lại sau lỗi không tạo việc thứ hai.
/// </summary>
public sealed class CaseClosedForCustomerHandler(ICustomerModuleApi customers) : IOutboxMessageHandler
{
    private sealed record Payload(Guid CaseId, Guid CustomerId);

    public string EventType => nameof(CaseClosedForCustomer);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<Payload>();
        if (data is null) return OutboxHandleResult.Failed;
        await customers.CaseClosedAsync(data.CustomerId, data.CaseId, cancellationToken);
        return OutboxHandleResult.Done;
    }
}
