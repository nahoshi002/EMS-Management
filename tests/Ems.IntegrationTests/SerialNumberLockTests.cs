using Ems.BuildingBlocks.Application.Persistence;
using Ems.Modules.Documents.Domain;
using Ems.Modules.Documents.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// Số tự sinh khi nhiều yêu cầu đồng thời (phát hiện khi kiểm thử tải NFR-PERF-001, 2026-11-15): "đếm + 1" cấp trùng số → 409. Với khóa cấp số
/// (sp_getapplock) trên SQL Server thật, các luồng song song nhận số liên tiếp, không trùng, không lỗi. EF InMemory không kiểm được điều này.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SerialNumberLockTests(EmsApiFixture api)
{
    [IntegrationFact]
    public async Task Parallel_allocations_under_the_lock_get_distinct_consecutive_numbers()
    {
        var company = Guid.NewGuid();
        var prefix = $"LOCK-{Guid.NewGuid():N}"[..20] + "-";
        const int workers = 24;

        var codes = await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Run(async () =>
        {
            using var scope = api.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<DocumentsDbContext>();
            var serial = scope.ServiceProvider.GetRequiredService<ISerialNumberLock>();
            return await serial.RunExclusiveAsync(db, $"TEST:{prefix}", async () =>
            {
                var existing = await db.Documents.IgnoreQueryFilters().AsNoTracking().Where(d => d.Code.StartsWith(prefix)).Select(d => d.Code).ToListAsync();
                var code = $"{prefix}{SequenceNumbers.Next(existing, prefix):000}";
                db.Documents.Add(Document.Create(company, code, "Kiểm tra khóa cấp số", "Quy_Trinh", "Noi_Bo"));
                await db.SaveChangesAsync();
                return code;
            }, CancellationToken.None);
        })));

        Assert.Equal(workers, codes.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, workers).Select(n => $"{prefix}{n:000}").Order(), codes.Order());
    }
}
