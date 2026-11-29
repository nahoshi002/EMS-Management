using Ems.BuildingBlocks.Application.Persistence;
using Ems.Modules.Communication.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// Đoạn độc quyền không transaction (sp_getapplock LockOwner='Session') dùng khi làm mới token Zalo OA (refresh token dùng một lần, AGENTS.md quy tắc 8:
/// không gọi hệ thống ngoài trong transaction): trên SQL Server thật, các luồng song song không bao giờ chạy phần thân cùng lúc, và khóa được trả lại
/// để lần sau lấy được ngay.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ExclusiveSectionTests(EmsApiFixture api)
{
    [IntegrationFact]
    public async Task Parallel_sections_on_the_same_resource_never_overlap_and_release_the_lock()
    {
        var resource = $"TEST:{Guid.NewGuid():N}";
        var inside = 0;
        var maxInside = 0;

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            using var scope = api.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CommunicationDbContext>();
            var section = scope.ServiceProvider.GetRequiredService<IExclusiveSection>();
            return await section.RunAsync(db, resource, async () =>
            {
                var now = Interlocked.Increment(ref inside);
                InterlockedMax(ref maxInside, now);
                await Task.Delay(50); // "gọi Zalo"
                Interlocked.Decrement(ref inside);
                return now;
            }, CancellationToken.None);
        })));

        Assert.Equal(1, maxInside);
        using var after = api.Services.CreateScope();
        var again = await after.ServiceProvider.GetRequiredService<IExclusiveSection>().RunAsync(
            after.ServiceProvider.GetRequiredService<CommunicationDbContext>(), resource, () => Task.FromResult(true), CancellationToken.None);
        Assert.True(again);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current) { }
    }
}
