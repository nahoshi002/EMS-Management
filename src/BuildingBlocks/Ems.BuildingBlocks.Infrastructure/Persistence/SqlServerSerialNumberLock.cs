using System.Data;
using Ems.BuildingBlocks.Application.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Khóa cấp số tuần tự bằng sp_getapplock (khóa ứng dụng của SQL Server, giữ tới hết transaction): chỉ các lần cấp số cùng <c>resource</c> chờ nhau.
/// Chạy trong execution strategy (EnableRetryOnFailure không cho mở transaction ngoài strategy); lỗi tạm thời → chạy lại cả đoạn sau khi bỏ các bản ghi
/// đang chờ thêm của lần trước. CSDL không phải SQL Server (kiểm thử đơn vị) → chạy thẳng, không khóa.
/// </summary>
public sealed class SqlServerSerialNumberLock : ISerialNumberLock
{
    private const int LockTimeoutMs = 15_000;

    public async Task<T> RunExclusiveAsync<T>(IUnitOfWork db, string resource, Func<Task<T>> body, CancellationToken cancellationToken)
    {
        if (db is not DbContext context) throw new InvalidOperationException("ISerialNumberLock cần DbContext của EF Core.");
        if (!context.Database.IsSqlServer()) return await body();

        var attempt = 0;
        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            if (attempt++ > 0)
                foreach (var entry in context.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList()) entry.State = EntityState.Detached;
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
            await context.Database.ExecuteSqlRawAsync(
                "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @timeout",
                [result, new SqlParameter("@resource", resource.Length > 255 ? resource[..255] : resource), new SqlParameter("@timeout", LockTimeoutMs)],
                cancellationToken);
            if (result.Value is int code && code < 0)
                throw new TimeoutException($"Không lấy được khóa cấp số '{resource}' (sp_getapplock = {code}).");
            var value = await body();
            await transaction.CommitAsync(cancellationToken);
            return value;
        });
    }
}
