using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;
using Ems.Modules.Organization.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// A8 (rà soát luồng 2026-12-11, SQ08): ghi hoàn tất Outbox chỉ khi Worker còn giữ lease. Hai Worker trên SQL Server thật: Worker A hết lease,
/// Worker B nhận lại việc → A ghi hoàn tất / gia hạn bị từ chối, trạng thái giữ theo B.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OutboxLeaseTests(EmsApiFixture api)
{
    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [IntegrationFact]
    public async Task A8_1_worker_whose_lease_expired_cannot_complete_after_another_worker_reclaimed_the_event()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var start = DateTimeOffset.UtcNow;
        Guid id;
        using (var scope = api.Services.CreateScope())
        {
            var company = (await scope.ServiceProvider.GetRequiredService<IOrganizationModuleApi>().GetActiveCompanyIdsAsync()).First();
            var db = scope.ServiceProvider.GetRequiredService<SharedDbContext>();
            // Hạn xử lý rất cũ: đứng đầu hàng chờ để mỗi Worker nhận đúng việc này với lô 1 việc.
            var outbox = OutboxEvent.Create(company, "Test", Guid.NewGuid(), $"Test.Lease.{run}",
                $$"""{"eventType":"Test.Lease.{{run}}","eventId":"{{Guid.NewGuid()}}"}""", new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), null);
            db.OutboxEvents.Add(outbox);
            await db.SaveChangesAsync();
            id = outbox.Id;
        }

        var lease = TimeSpan.FromSeconds(120);
        using var scopeA = api.Services.CreateScope();
        using var scopeB = api.Services.CreateScope();
        var workerA = new OutboxStore(scopeA.ServiceProvider.GetRequiredService<SharedDbContext>(), new ManualClock(start));
        var workerB = new OutboxStore(scopeB.ServiceProvider.GetRequiredService<SharedDbContext>(), new ManualClock(start.AddSeconds(200)));

        var claimedA = Assert.Single(await workerA.ClaimAsync(1, lease, CancellationToken.None));
        Assert.Equal(id, claimedA.Id);
        // Worker A xử lý quá lâu: lease hết (start + 120 giây); Worker B nhận lại lúc start + 200 giây.
        var claimedB = Assert.Single(await workerB.ClaimAsync(1, lease, CancellationToken.None));
        Assert.Equal(id, claimedB.Id);
        Assert.NotEqual(claimedA.LeaseUntil, claimedB.LeaseUntil);

        Assert.False(await workerA.CompleteAsync(id, claimedA.LeaseUntil, OutboxHandleResult.Done, null, CancellationToken.None));
        Assert.Null(await workerA.RenewLeaseAsync(id, claimedA.LeaseUntil, lease, CancellationToken.None));
        var row = await ReadAsync(id);
        Assert.Equal((OutboxStates.Processing, claimedB.LeaseUntil), (row.State, row.LeaseUntil)); // trạng thái giữ theo B

        Assert.True(await workerB.CompleteAsync(id, claimedB.LeaseUntil, OutboxHandleResult.Done, null, CancellationToken.None));
        Assert.Equal(OutboxStates.Done, (await ReadAsync(id)).State);
        // A ghi muộn sau khi B đã xong cũng không đổi kết quả.
        Assert.False(await workerA.CompleteAsync(id, claimedA.LeaseUntil, OutboxHandleResult.Retry, start.AddMinutes(1), CancellationToken.None));
        Assert.Equal(OutboxStates.Done, (await ReadAsync(id)).State);
    }

    private async Task<OutboxEvent> ReadAsync(Guid id)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<SharedDbContext>().OutboxEvents.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == id);
    }
}
