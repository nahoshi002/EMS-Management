using System.Collections.Concurrent;
using System.Data;
using Ems.BuildingBlocks.Application.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// <see cref="IExclusiveSection"/> trên SQL Server: sp_getapplock với LockOwner = 'Session' trên kết nối của DbContext (giữ mở trong suốt đoạn), giải phóng
/// bằng sp_releaseapplock – không transaction. CSDL khác (InMemory khi kiểm thử) dùng khóa trong tiến trình.
/// </summary>
public sealed class SqlServerExclusiveSection : IExclusiveSection
{
    private const int LockTimeoutMs = 30_000;
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Local = new();

    public async Task<T> RunAsync<T>(IUnitOfWork db, string resource, Func<Task<T>> body, CancellationToken cancellationToken)
    {
        if (db is not DbContext context) throw new InvalidOperationException("IExclusiveSection cần DbContext của EF Core.");
        var name = resource.Length > 255 ? resource[..255] : resource;
        if (!context.Database.IsSqlServer())
        {
            var gate = Local.GetOrAdd(name, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                return await body();
            }
            finally
            {
                gate.Release();
            }
        }

        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
            await context.Database.ExecuteSqlRawAsync(
                "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = @timeout",
                [result, new SqlParameter("@resource", name), new SqlParameter("@timeout", LockTimeoutMs)], cancellationToken);
            if (result.Value is int code && code < 0) throw new TimeoutException($"Không lấy được khóa '{name}' (sp_getapplock = {code}).");
            try
            {
                return await body();
            }
            finally
            {
                await context.Database.ExecuteSqlRawAsync("EXEC sp_releaseapplock @Resource = @resource, @LockOwner = 'Session'",
                    [new SqlParameter("@resource", name)], CancellationToken.None);
            }
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }
}
