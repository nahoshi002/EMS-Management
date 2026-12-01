using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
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

public sealed record ExportTypeDto(string Type, string RequiredPermission, IReadOnlyList<string> Filters, string? Title = null);

public sealed record ExportFile(byte[] Content, string FileName, int Rows);

/// <summary>Loại dữ liệu người gọi được xuất (có quyền đọc của loại đó).</summary>
[AllowAuthenticated]
public sealed record ListExportTypesQuery : IQuery<IReadOnlyList<ExportTypeDto>>;

/// <summary>
/// Xuất một loại dữ liệu với bộ lọc như API danh sách: CSV (mặc định) hoặc xlsx (quyết định 2026-11-23). Quyền kiểm tra theo bộ xuất (quyền đọc của loại
/// dữ liệu; bộ xuất danh sách gọi lại chính truy vấn danh sách nên cùng phạm vi).
/// </summary>
[AllowAuthenticated]
/// <param name="ColumnFilters">Tham số <c>Filter</c> lặp được (lọc theo cột như màn danh sách, ADR-0011).</param>
public sealed record ExportDataQuery(string Type, IReadOnlyDictionary<string, string?> Filters, ExportFormat Format = ExportFormat.Csv,
    IReadOnlyList<string>? ColumnFilters = null) : IQuery<ExportFile>;

internal sealed class ExportHandlers(
    IPlatformDbContext db,
    IPermissionService permissions,
    IAccessDeniedRecorder denied,
    IEnumerable<IExportHandler> handlers,
    IOptions<ExportOptions> options,
    ITabularDocumentWriter writer,
    IReportHeaderBuilder headers,
    TimeProvider clock) :
    IQueryHandler<ListExportTypesQuery, IReadOnlyList<ExportTypeDto>>,
    IQueryHandler<ExportDataQuery, ExportFile>
{
    public async Task<Result<IReadOnlyList<ExportTypeDto>>> Handle(ListExportTypesQuery query, CancellationToken cancellationToken)
    {
        var allowed = new List<ExportTypeDto>();
        foreach (var handler in handlers.OrderBy(h => h.ExportType))
            if (await permissions.HasPermissionAsync(handler.RequiredPermission, cancellationToken))
                allowed.Add(new ExportTypeDto(handler.ExportType, handler.RequiredPermission, handler.Filters, Texts.T(ExportTitles.Of(handler.ExportType) ?? handler.Title))); // tên trên màn hình theo ngôn ngữ người xem; tệp xuất vẫn tiếng Việt
        return Result.Success<IReadOnlyList<ExportTypeDto>>(allowed);
    }

    public async Task<Result<ExportFile>> Handle(ExportDataQuery query, CancellationToken cancellationToken)
    {
        var handler = handlers.FirstOrDefault(h => h.ExportType.Equals(query.Type?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (handler is null)
            return Error.BusinessRule("EXPORT_TYPE_NOT_SUPPORTED", Texts.F("Loại dữ liệu '{0}' chưa hỗ trợ xuất.", query.Type));

        // Cùng quyền với danh sách (BR-IAM-01): thiếu quyền → 403 và ghi nhật ký từ chối (AC12).
        if (!await permissions.HasPermissionAsync(handler.RequiredPermission, cancellationToken))
        {
            await denied.RecordAsync($"Export:{handler.ExportType}", handler.RequiredPermission, cancellationToken);
            return CommonErrors.Forbidden;
        }

        // Sort_By: thứ tự như màn hình danh sách (bộ xuất danh sách chuyển cho truy vấn; bộ xuất khác bỏ qua).
        var unknown = query.Filters.Keys.Where(k => !k.Equals("Sort_By", StringComparison.OrdinalIgnoreCase)
            && !handler.Filters.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unknown.Count > 0)
        {
            var message = $"Tham số lọc không hỗ trợ cho {handler.ExportType}: {string.Join(", ", unknown)}. Hỗ trợ: {string.Join(", ", handler.Filters)}.";
            return Error.Validation("EXPORT_FILTER_INVALID", message, unknown.ToDictionary(k => k, _ => new[] { message }));
        }

        // Lọc theo cột (ADR-0011): bộ xuất đi qua truy vấn danh sách áp cùng whitelist; bộ xuất khác từ chối thay vì bỏ qua lặng lẽ.
        var columns = ListFilter.ParseAll(query.ColumnFilters);
        if (columns.Count > 0 && !handler.SupportsColumnFilters)
        {
            var message = $"{handler.ExportType} chưa hỗ trợ xuất theo bộ lọc cột; hãy bỏ lọc cột rồi xuất.";
            return Error.Validation("EXPORT_FILTER_INVALID", message, new Dictionary<string, string[]> { ["Filter"] = [message] });
        }

        var maxRows = options.Value.MaxRows;
        var table = await handler.ExportAsync(new ExportFilters(query.Filters, columns), maxRows, cancellationToken);
        if (table.IsFailure) return table.Error;
        if (table.Value.Rows.Count > maxRows)
            return Error.BusinessRule("EXPORT_TOO_LARGE", Texts.F("Kết quả vượt {0} dòng; hãy thu hẹp bộ lọc.", maxRows));

        // FR-SYS-007: nhật ký xuất tệp – loại, bộ lọc, số dòng. Ghi trước khi trả tệp.
        db.RecordAccess($"Export:{handler.ExportType}", null, "Export",
            new { type = handler.ExportType, filters = query.Filters, columnFilters = query.ColumnFilters, rows = table.Value.Rows.Count, format = query.Format.ToString() });
        await db.SaveChangesAsync(cancellationToken);

        var name = $"{handler.ExportType}-{clock.GetLocalToday():yyyyMMdd}.{ExportFormats.Extension(query.Format)}";
        if (query.Format == ExportFormat.Csv)
            return new ExportFile(Csv.Write(new[] { table.Value.Columns.AsEnumerable<string?>() }.Concat(table.Value.Rows)), name, table.Value.Rows.Count);
        var notes = new List<string> { $"Xuất lúc {TimeZoneInfo.ConvertTime(clock.GetUtcNow(), EmsTime.Vietnam):dd/MM/yyyy HH:mm} · {table.Value.Rows.Count} dòng" };
        var applied = query.Filters.Where(f => !string.IsNullOrWhiteSpace(f.Value)).Select(f => $"{f.Key} = {f.Value}").ToList();
        if (applied.Count > 0) notes.Add($"Bộ lọc: {string.Join("; ", applied)}");
        // Thể thức văn bản "DANH SÁCH" (NĐ 30/2020 – 2026-11-28): phần đầu, trích yếu tiếng Việt, khối ký.
        var title = ExportTitles.Of(handler.ExportType) ?? handler.Title;
        var document = new TabularDocument($"Danh sách {char.ToLower(title[0], System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))}{title[1..]}", notes,
            [new DocumentSection(title, table.Value, (handler as ITypedExport)?.Kinds)])
        {
            Header = await headers.BuildAsync(ReportDocumentTypes.List, "DS", cancellationToken),
        };
        return new ExportFile(writer.Write(document, query.Format), name, table.Value.Rows.Count);
    }
}
