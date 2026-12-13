using System.Reflection;
using Ems.BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Support;

/// <summary>Các DbContext phân hệ đăng ký trong TestApp.</summary>
public sealed record TestDbContextTypes(IReadOnlyList<Type> Types);

/// <summary>
/// LN-C17 trên EF InMemory: bản SQL (<c>SqlRecordExistence</c>) trả null khi không phải SQL Server, nên host kiểm thử đơn vị tra theo mô hình EF – thực thể
/// ánh xạ tới [schema].[bảng], lọc cột khóa và Company_ID, bỏ bộ lọc toàn cục (bỏ qua phạm vi quyền). Câu SQL thật kiểm ở Ems.IntegrationTests.
/// </summary>
public sealed class InMemoryRecordExistence(IServiceProvider services, TestDbContextTypes contexts) : IRecordExistence
{
    private static readonly MethodInfo ExistsMethod =
        typeof(InMemoryRecordExistence).GetMethod(nameof(ExistsAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    public async Task<bool?> ExistsInCompanyAsync(RecordTable table, Guid id, Guid companyId, CancellationToken cancellationToken = default)
    {
        foreach (var contextType in contexts.Types)
        {
            var context = (DbContext)services.GetRequiredService(contextType);
            var entity = context.Model.GetEntityTypes().FirstOrDefault(e =>
                !e.IsOwned() && e.GetTableName() == table.Table && e.GetSchema() == table.Schema);
            if (entity is null) continue;
            var key = entity.GetProperties().FirstOrDefault(p => p.GetColumnName() == table.KeyColumn);
            var company = entity.GetProperties().FirstOrDefault(p => p.GetColumnName() == RecordTable.CompanyColumn);
            if (key is null || company is null) return null;
            var task = (Task<bool>)ExistsMethod.MakeGenericMethod(entity.ClrType)
                .Invoke(null, [context, key.Name, company.Name, id, companyId, cancellationToken])!;
            return await task;
        }
        return null;
    }

    private static Task<bool> ExistsAsync<TEntity>(DbContext context, string key, string company, Guid id, Guid companyId,
        CancellationToken cancellationToken) where TEntity : class =>
        context.Set<TEntity>().IgnoreQueryFilters()
            .AnyAsync(e => EF.Property<Guid>(e, key) == id && EF.Property<Guid>(e, company) == companyId, cancellationToken);
}
