using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;
using Ems.Modules.Organization.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Ems.IntegrationTests;

/// <summary>
/// Vòng Outbox (tối ưu 2026-11-29) trên SQL Server thật: lô đầy thì xử lý tiếp ngay (không chờ chu kỳ sau); sự kiện không có bộ xử lý được hoàn tất
/// theo lô bằng một lệnh (vẫn giữ dòng – không xóa Outbox).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OutboxProcessorTests(EmsApiFixture api)
{
    [IntegrationFact]
    public async Task Full_batches_continue_immediately_and_unhandled_events_are_completed_in_bulk()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var eventType = $"Test.Unhandled.{run}";
        Guid company;
        List<Guid> ids;
        using (var scope = api.Services.CreateScope())
        {
            company = (await scope.ServiceProvider.GetRequiredService<IOrganizationModuleApi>().GetActiveCompanyIdsAsync()).First();
            var db = scope.ServiceProvider.GetRequiredService<SharedDbContext>();
            var now = DateTimeOffset.UtcNow.AddSeconds(-1);
            var events = Enumerable.Range(0, 12).Select(i => OutboxEvent.Create(company, "Test", Guid.NewGuid(), $"{eventType}:{i}",
                $$"""{"eventType":"{{eventType}}","eventId":"{{Guid.NewGuid()}}"}""", now, null)).ToList();
            db.OutboxEvents.AddRange(events);
            await db.SaveChangesAsync();
            ids = events.Select(e => e.Id).ToList();
        }

        // Lô 5 việc, chu kỳ 60 giây: 12 việc chỉ xong trong vài giây nếu lô đầy được xử lý tiếp ngay.
        var options = Options.Create(new OutboxOptions { BatchSize = 5, PollIntervalSeconds = 60 });
        var processor = new OutboxProcessor(api.Services.GetRequiredService<IServiceScopeFactory>(), options, TimeProvider.System,
            NullLogger<OutboxProcessor>.Instance);
        using var stop = new CancellationTokenSource();
        await processor.StartAsync(stop.Token);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline && await DoneAsync(ids) < ids.Count) await Task.Delay(200);
        }
        finally
        {
            await stop.CancelAsync();
            await processor.StopAsync(CancellationToken.None);
        }
        Assert.Equal(ids.Count, await DoneAsync(ids)); // vẫn còn đủ 12 dòng, trạng thái Done
    }

    private async Task<int> DoneAsync(IReadOnlyCollection<Guid> ids)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<SharedDbContext>().OutboxEvents.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(e => ids.Contains(e.Id) && e.State == OutboxStates.Done);
    }
}
