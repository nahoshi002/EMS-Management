using System.Linq.Expressions;
using System.Reflection;
using Ems.BuildingBlocks.Application.DataCorrection;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.BuildingBlocks.Infrastructure.DataCorrection;

/// <summary>
/// Nguồn sửa dữ liệu chung cho một DbContext (chốt 2026-11-28, ADR-0009): đọc metadata EF Core (bảng, cột, kiểu, độ dài, enum), tìm/xem/sửa
/// theo tên cột. Bộ lọc công ty của DbContext vẫn áp dụng. Sửa qua change tracker nên <see cref="EmsDbContext"/> tự ghi Audit_Log trước/sau,
/// đánh dấu người cập nhật, chặn bảng chỉ thêm; Row_Version mong đợi chống ghi đè đồng thời. Không có thao tác xóa.
/// </summary>
public sealed class DbContextCorrectionSource<TContext>(TContext context) : IDataCorrectionSource where TContext : EmsDbContext
{
    private static readonly HashSet<string> SystemProperties =
        [nameof(Entity.Id), "CompanyId", "CreatedAt", "CreatedByUserId", "UpdatedAt", "UpdatedByUserId", "RowVersion"];

    private static readonly MethodInfo SearchMethod = typeof(DbContextCorrectionSource<TContext>)
        .GetMethod(nameof(SearchCore), BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly MethodInfo FindMethod = typeof(DbContextCorrectionSource<TContext>)
        .GetMethod(nameof(FindCore), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private IReadOnlyList<(CorrectionTable Table, IEntityType Type)>? _tables;

    public IReadOnlyList<CorrectionTable> Tables => Map().Select(t => t.Table).ToList();

    // Mô hình thiết kế: có cả cấu hình "loại khỏi migration" (bảng dùng chung khai lại trong từng context) mà mô hình chạy không giữ.
    private IReadOnlyList<(CorrectionTable Table, IEntityType Type)> Map() =>
        _tables ??= Describe(context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model);

    /// <summary>Bảng của context (bỏ bảng dùng chung/không thuộc migration của context, bảng không có khóa Guid "Id").</summary>
    private static List<(CorrectionTable, IEntityType)> Describe(IModel model)
    {
        var result = new List<(CorrectionTable, IEntityType)>();
        foreach (var type in model.GetEntityTypes().Where(t => !t.IsOwned() && t.FindPrimaryKey() is { Properties.Count: 1 }))
        {
            var tableName = type.GetTableName();
            var schema = type.GetSchema();
            if (tableName is null || schema is null || type.IsTableExcludedFromMigrations()) continue;
            var key = type.FindPrimaryKey()!.Properties[0];
            if (key.Name != nameof(Entity.Id) || key.ClrType != typeof(Guid)) continue;
            var keyName = $"{schema}.{tableName}";
            if (CorrectionPolicy.HiddenTables.Contains(keyName)) continue;

            var store = StoreObjectIdentifier.Table(tableName, schema);
            var catalog = ModelCatalog.Find(schema, tableName);
            var fields = new List<CorrectionField>();
            foreach (var p in type.GetProperties())
            {
                var column = p.GetColumnName(store);
                if (column is null || p.ClrType == typeof(byte[]) && p.Name != "RowVersion") continue;
                if (CorrectionPolicy.IsSecretColumn(column, catalog?.Fields.GetValueOrDefault(column))) continue;
                if (p.Name == "RowVersion") continue; // gửi riêng
                var clr = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                var kind = CorrectionValues.KindOf(p.ClrType);
                if (kind == "Unsupported") continue;
                fields.Add(new CorrectionField(column, p.Name, kind, p.IsNullable, p.GetMaxLength(),
                    clr.IsEnum ? Enum.GetNames(clr) : null, SystemProperties.Contains(p.Name)));
            }

            string? readOnly = null;
            if (typeof(IAppendOnly).IsAssignableFrom(type.ClrType)) readOnly = "Bảng chỉ thêm (AGENTS.md quy tắc 10) – chỉ xem.";
            else if (type.FindProperty("RowVersion") is null) readOnly = "Bảng không có Row_Version – không sửa được an toàn.";
            else if (CorrectionPolicy.ManagedElsewhere.TryGetValue(keyName, out var elsewhere)) readOnly = elsewhere;

            result.Add((new CorrectionTable(keyName, schema, tableName, readOnly, fields), type));
        }
        return result;
    }

    private (CorrectionTable Table, IEntityType Type)? Find(string table) =>
        Map().FirstOrDefault(t => string.Equals(t.Table.Key, table, StringComparison.OrdinalIgnoreCase)) is { Table: not null } hit ? hit : null;

    public async Task<IReadOnlyList<CorrectionRow>> SearchAsync(string table, string? search, IReadOnlyList<string> searchColumns, int take,
        CancellationToken cancellationToken = default)
    {
        if (Find(table) is not { } t) return [];
        var properties = searchColumns
            .Select(c => t.Table.Fields.FirstOrDefault(f => f.Column == c && f.Kind == CorrectionKinds.Text)?.Property)
            .OfType<string>().ToList();
        var task = (Task<List<object>>)SearchMethod.MakeGenericMethod(t.Type.ClrType)
            .Invoke(this, [search?.Trim(), properties, Math.Clamp(take, 1, 200), t.Type.FindProperty("CreatedAt") is not null, cancellationToken])!;
        var rows = await task;
        return rows.Select(e => new CorrectionRow(Id(e), Values(t, e))).ToList();
    }

    public async Task<CorrectionRecord?> GetAsync(string table, Guid id, CancellationToken cancellationToken = default)
    {
        if (Find(table) is not { } t) return null;
        var entity = await FindAsync(t.Type, id, tracking: false, cancellationToken);
        return entity is null ? null : Record(t, entity);
    }

    public async Task<bool> ExistsAsync(string table, Guid id, CancellationToken cancellationToken = default) =>
        Find(table) is { } t && await FindAsync(t.Type, id, tracking: false, cancellationToken) is not null;

    public async Task RecordAsync(string table, Guid id, string action, object details, CancellationToken cancellationToken = default)
    {
        context.RecordAccess(Find(table)?.Table.Table ?? table, id, action, details);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result<CorrectionRecord>> ApplyAsync(string table, Guid id, byte[] rowVersion, IReadOnlyDictionary<string, string?> values,
        string action, object details, CancellationToken cancellationToken = default)
    {
        if (Find(table) is not { } t) return CommonErrors.NotFound(table);
        if (t.Table.ReadOnlyReason is { } reason) return Error.BusinessRule("OVERRIDE_TABLE_READ_ONLY", reason);
        var entity = await FindAsync(t.Type, id, tracking: true, cancellationToken);
        if (entity is null) return CommonErrors.NotFound(t.Table.Table);

        // Row_Version: so sánh ngay (giống lệnh sửa thường) rồi đặt giá trị gốc để SQL Server chặn ghi đè đồng thời (quy tắc 9).
        if (entity is IHasRowVersion versioned && context.CheckAndTrackVersion(versioned, rowVersion) is { IsFailure: true } stale) return stale.Error;
        var entry = context.Entry(entity);
        foreach (var (column, raw) in values)
        {
            var field = t.Table.Fields.FirstOrDefault(f => string.Equals(f.Column, column, StringComparison.OrdinalIgnoreCase));
            if (field is null) return Error.Validation("OVERRIDE_FIELD_UNKNOWN", Texts.F("Không có cột {0} (hoặc cột bị ẩn).", column),
                new Dictionary<string, string[]> { [column] = ["Không có cột này."] });
            if (field.System) return Error.Validation("OVERRIDE_FIELD_SYSTEM", Texts.F("{0} là trường hệ thống, không sửa được.", column),
                new Dictionary<string, string[]> { [column] = ["Trường hệ thống."] });
            var property = entry.Property(field.Property);
            var parsed = CorrectionValues.Parse(field.Column, property.Metadata.ClrType, raw, field.Nullable, field.MaxLength);
            if (parsed.IsFailure) return parsed.Error;
            property.CurrentValue = parsed.Value;
        }

        context.RecordAccess(t.Table.Table, id, action, details);
        await context.SaveChangesAsync(cancellationToken);
        return Record(t, entity);
    }

    private Task<object?> FindAsync(IEntityType type, Guid id, bool tracking, CancellationToken cancellationToken) =>
        (Task<object?>)FindMethod.MakeGenericMethod(type.ClrType).Invoke(this, [id, tracking, cancellationToken])!;

    private async Task<object?> FindCore<T>(Guid id, bool tracking, CancellationToken cancellationToken) where T : class
    {
        IQueryable<T> query = context.Set<T>();
        if (!tracking) query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(x => EF.Property<Guid>(x, nameof(Entity.Id)) == id, cancellationToken);
    }

    private async Task<List<object>> SearchCore<T>(string? search, List<string> properties, int take, bool hasCreatedAt,
        CancellationToken cancellationToken) where T : class
    {
        IQueryable<T> query = context.Set<T>().AsNoTracking();
        if (Guid.TryParse(search, out var id))
        {
            query = query.Where(x => EF.Property<Guid>(x, nameof(Entity.Id)) == id);
        }
        else if (!string.IsNullOrEmpty(search) && properties.Count > 0)
        {
            var x = Expression.Parameter(typeof(T), "x");
            var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
            var term = Expression.Constant(search);
            Expression? body = null;
            foreach (var name in properties)
            {
                var access = Expression.Call(typeof(EF), nameof(EF.Property), [typeof(string)], x, Expression.Constant(name));
                var test = Expression.AndAlso(Expression.NotEqual(access, Expression.Constant(null, typeof(string))), Expression.Call(access, contains, term));
                body = body is null ? test : Expression.OrElse(body, test);
            }
            query = query.Where(Expression.Lambda<Func<T, bool>>(body!, x));
        }
        if (hasCreatedAt) query = query.OrderByDescending(e => EF.Property<DateTimeOffset>(e, "CreatedAt"));
        return (await query.Take(take).ToListAsync(cancellationToken)).Cast<object>().ToList();
    }

    private Guid Id(object entity) => (Guid)context.Entry(entity).Property(nameof(Entity.Id)).CurrentValue!;

    private Dictionary<string, string?> Values((CorrectionTable Table, IEntityType Type) t, object entity)
    {
        var entry = context.Entry(entity);
        return t.Table.Fields.ToDictionary(f => f.Column, f => CorrectionValues.Format(entry.Property(f.Property).CurrentValue),
            StringComparer.OrdinalIgnoreCase);
    }

    private CorrectionRecord Record((CorrectionTable Table, IEntityType Type) t, object entity)
    {
        var rowVersion = context.Entry(entity).Property("RowVersion");
        var version = t.Type.FindProperty("RowVersion") is null ? null : rowVersion.CurrentValue as byte[];
        return new CorrectionRecord(Id(entity), version is null ? null : Convert.ToBase64String(version), Values(t, entity));
    }
}

public static class DataCorrectionRegistration
{
    /// <summary>Đăng ký DbContext của phân hệ làm nguồn cho công cụ quản trị dữ liệu (một dòng mỗi phân hệ).</summary>
    public static IServiceCollection AddDataCorrection<TContext>(this IServiceCollection services) where TContext : EmsDbContext =>
        services.AddScoped<IDataCorrectionSource, DbContextCorrectionSource<TContext>>();
}
