using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Platform.Application.Exports;

// FR-SYS-006 "xuất theo quyền"; SRS quy ước chung "Xuất dữ liệu tuân cùng phạm vi quyền"; FR-IAM-005 (xuất tệp tuân quyền trường);
// FR-SYS-007 (nhật ký xuất tệp); NFR-SEC-001 (xuất tệp không lộ dữ liệu ngoài quyền).

/// <summary>Giới hạn số dòng xuất đồng bộ – giả định kỹ thuật (cấu hình "Exports"); vượt thì yêu cầu thu hẹp bộ lọc.</summary>
public sealed class ExportOptions
{
    public const string SectionName = "Exports";

    public int MaxRows { get; set; } = 50_000;
}

public sealed record ExportTypeDto(string Type, string RequiredPermission, IReadOnlyList<string> Filters);

public sealed record ExportFile(byte[] Content, string FileName, int Rows);

/// <summary>Loại dữ liệu người gọi được xuất (có quyền đọc của loại đó).</summary>
[AllowAuthenticated]
public sealed record ListExportTypesQuery : IQuery<IReadOnlyList<ExportTypeDto>>;

/// <summary>Xuất CSV một loại dữ liệu với bộ lọc như API danh sách. Quyền kiểm tra theo bộ xuất (quyền đọc của loại dữ liệu).</summary>
[AllowAuthenticated]
public sealed record ExportDataQuery(string Type, IReadOnlyDictionary<string, string?> Filters) : IQuery<ExportFile>;

internal sealed class ExportHandlers(
    IPlatformDbContext db,
    IPermissionService permissions,
    IAccessDeniedRecorder denied,
    IEnumerable<IExportHandler> handlers,
    IOptions<ExportOptions> options,
    TimeProvider clock) :
    IQueryHandler<ListExportTypesQuery, IReadOnlyList<ExportTypeDto>>,
    IQueryHandler<ExportDataQuery, ExportFile>
{
    public async Task<Result<IReadOnlyList<ExportTypeDto>>> Handle(ListExportTypesQuery query, CancellationToken cancellationToken)
    {
        var allowed = new List<ExportTypeDto>();
        foreach (var handler in handlers.OrderBy(h => h.ExportType))
            if (await permissions.HasPermissionAsync(handler.RequiredPermission, cancellationToken))
                allowed.Add(new ExportTypeDto(handler.ExportType, handler.RequiredPermission, handler.Filters));
        return Result.Success<IReadOnlyList<ExportTypeDto>>(allowed);
    }

    public async Task<Result<ExportFile>> Handle(ExportDataQuery query, CancellationToken cancellationToken)
    {
        var handler = handlers.FirstOrDefault(h => h.ExportType.Equals(query.Type?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (handler is null)
            return Error.BusinessRule("EXPORT_TYPE_NOT_SUPPORTED", $"Loại dữ liệu '{query.Type}' chưa hỗ trợ xuất.");

        // Cùng quyền với danh sách (BR-IAM-01): thiếu quyền → 403 và ghi nhật ký từ chối (AC12).
        if (!await permissions.HasPermissionAsync(handler.RequiredPermission, cancellationToken))
        {
            await denied.RecordAsync($"Export:{handler.ExportType}", handler.RequiredPermission, cancellationToken);
            return CommonErrors.Forbidden;
        }

        var unknown = query.Filters.Keys.Where(k => !handler.Filters.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0)
        {
            var message = $"Tham số lọc không hỗ trợ cho {handler.ExportType}: {string.Join(", ", unknown)}. Hỗ trợ: {string.Join(", ", handler.Filters)}.";
            return Error.Validation("EXPORT_FILTER_INVALID", message, unknown.ToDictionary(k => k, _ => new[] { message }));
        }

        var maxRows = options.Value.MaxRows;
        var table = await handler.ExportAsync(new ExportFilters(query.Filters), maxRows, cancellationToken);
        if (table.IsFailure) return table.Error;
        if (table.Value.Rows.Count > maxRows)
            return Error.BusinessRule("EXPORT_TOO_LARGE", $"Kết quả vượt {maxRows} dòng; hãy thu hẹp bộ lọc.");

        // FR-SYS-007: nhật ký xuất tệp – loại, bộ lọc, số dòng. Ghi trước khi trả tệp.
        db.RecordAccess($"Export:{handler.ExportType}", null, "Export",
            new { type = handler.ExportType, filters = query.Filters, rows = table.Value.Rows.Count });
        await db.SaveChangesAsync(cancellationToken);

        var content = Csv.Write(new[] { table.Value.Columns.AsEnumerable<string?>() }.Concat(table.Value.Rows));
        return new ExportFile(content, $"{handler.ExportType}-{clock.GetLocalToday():yyyyMMdd}.csv", table.Value.Rows.Count);
    }
}
