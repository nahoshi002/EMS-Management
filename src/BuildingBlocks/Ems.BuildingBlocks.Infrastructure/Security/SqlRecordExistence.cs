using Ems.BuildingBlocks.Application.DataCorrection;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Ems.BuildingBlocks.Infrastructure.Security;

/// <summary>
/// LN-C17: kiểm hồ sơ có thật trong công ty, bỏ qua phạm vi quyền, bằng một câu SQL có tham số trên kết nối của <see cref="SharedDbContext"/>:
/// <c>SELECT TOP (1) 1 FROM [schema].[bảng] WHERE [khóa] = @id AND [Company_ID] = @company</c>.
/// Tên schema/bảng/cột chỉ lấy từ danh mục sinh từ sổ 06 (<see cref="ModelCatalog"/>) và được kiểm lại ở đây; giá trị luôn là tham số.
/// CSDL không phải SQL Server (InMemory khi kiểm thử) → null (không xác định, không ghi nhật ký).
/// </summary>
public sealed class SqlRecordExistence(SharedDbContext db) : IRecordExistence
{
    public async Task<bool?> ExistsInCompanyAsync(RecordTable table, Guid id, Guid companyId, CancellationToken cancellationToken = default)
    {
        if (!db.Database.IsSqlServer()) return null;

        // Phòng thủ nhiều lớp: chỉ chấp nhận đúng bảng/cột có trong danh mục, tên chỉ gồm chữ, số, gạch dưới.
        var catalog = ModelCatalog.Find(table.Schema, table.Table);
        if (catalog is null || !catalog.Fields.ContainsKey(table.KeyColumn) || !catalog.Fields.ContainsKey(RecordTable.CompanyColumn)) return null;
        if (!RecordTables.IsSafeIdentifier(table.Schema) || !RecordTables.IsSafeIdentifier(table.Table) || !RecordTables.IsSafeIdentifier(table.KeyColumn))
            return null;

        var sql = $"SELECT TOP (1) 1 AS [Value] FROM [{table.Schema}].[{table.Table}] WHERE [{table.KeyColumn}] = @id AND [{RecordTable.CompanyColumn}] = @company";
        var rows = await db.Database
            .SqlQueryRaw<int>(sql, new SqlParameter("@id", id), new SqlParameter("@company", companyId))
            .ToListAsync(cancellationToken);
        return rows.Count > 0;
    }
}
