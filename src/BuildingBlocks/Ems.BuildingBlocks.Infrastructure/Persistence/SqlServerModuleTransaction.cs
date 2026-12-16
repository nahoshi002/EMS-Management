using System.Data.Common;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Giao dịch dùng chung giữa các DbContext phân hệ của một yêu cầu (scoped – <see cref="IModuleTransaction"/>, rà soát luồng 2026-12-11 B2/B3).
/// Các phân hệ cùng một CSDL nên dùng chung MỘT kết nối và MỘT giao dịch SQL (không leo thang giao dịch phân tán): context chủ mở giao dịch,
/// context tham gia được trỏ sang kết nối đó (<c>SetDbConnection</c>, không sở hữu) và dùng giao dịch đó (<c>UseTransaction</c>). Xong thì bỏ giao dịch
/// nhưng vẫn dùng chung kết nối tới hết yêu cầu (EF đã hủy kết nối riêng khi đổi); context chủ sở hữu và đóng kết nối.
/// Chạy trong execution strategy của context chủ (EnableRetryOnFailure không cho mở giao dịch ngoài strategy). Lỗi tạm thời giữa chừng KHÔNG chạy
/// lại thân (thay đổi của lần trước đã nằm trong bộ theo dõi các context) – hoàn tác toàn bộ và báo lỗi để người dùng thử lại.
/// </summary>
public sealed class SqlServerModuleTransaction : IModuleTransaction
{
    private DbContext? _owner;
    private DbTransaction? _transaction;
    private readonly List<DbContext> _joined = [];

    /// <summary>Đang có giao dịch chung (cho kiểm thử).</summary>
    public bool IsActive => _transaction is not null;

    public async Task<Result<T>> RunAsync<T>(IUnitOfWork owner, Func<Task<Result<T>>> body, CancellationToken cancellationToken)
    {
        var context = AsContext(owner);
        if (_owner is not null)
        {
            // Lồng nhau: dùng lại giao dịch đang chạy, kết quả do giao dịch ngoài cùng chốt.
            await EnlistAsync(owner, cancellationToken);
            return await body();
        }
        if (!context.Database.IsRelational()) return await body();

        var attempt = 0;
        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            if (attempt++ > 0)
                throw new InvalidOperationException(
                    "Kết nối CSDL lỗi tạm thời giữa giao dịch nhiều phân hệ; mọi thay đổi đã được hoàn tác – hãy thử lại thao tác.");
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            _owner = context;
            _transaction = transaction.GetDbTransaction();
            try
            {
                var result = await body();
                if (result.IsSuccess) await transaction.CommitAsync(cancellationToken);
                else await transaction.RollbackAsync(CancellationToken.None);
                return result;
            }
            finally
            {
                Release();
            }
        });
    }

    public async Task EnlistAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        if (_owner is null || _transaction is null) return;
        var context = AsContext(unit);
        if (ReferenceEquals(context, _owner) || _joined.Any(j => ReferenceEquals(j, context))) return;
        if (context.Database.CurrentTransaction is not null)
            throw new InvalidOperationException($"{context.GetType().Name} đang có giao dịch riêng, không tham gia giao dịch chung được.");
        if (!ReferenceEquals(context.Database.GetDbConnection(), _transaction.Connection))
            context.Database.SetDbConnection(_transaction.Connection, contextOwnsConnection: false);
        _joined.Add(context);
        await context.Database.UseTransactionAsync(_transaction, cancellationToken);
    }

    private void Release()
    {
        foreach (var context in _joined) context.Database.UseTransaction(null);
        _joined.Clear();
        _owner = null;
        _transaction = null;
    }

    private static DbContext AsContext(IUnitOfWork unit) =>
        unit as DbContext ?? throw new InvalidOperationException("IModuleTransaction cần DbContext của EF Core.");
}
