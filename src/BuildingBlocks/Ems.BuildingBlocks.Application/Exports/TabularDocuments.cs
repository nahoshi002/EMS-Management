using System.Globalization;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Exports;

// Tệp Office (quyết định chủ dự án 2026-11-23): danh sách xuất xlsx; báo cáo xuất xlsx + pdf; nhập xlsx theo mẫu. Lớp ứng dụng chỉ biết bảng dữ liệu –
// Infrastructure (ClosedXML, PDFsharp-MigraDoc) dựng tệp.

/// <summary>Kiểu ô khi ghi xlsx/pdf (mặc định chữ – giữ nguyên số 0 đầu mã, chặn công thức).</summary>
public enum CellKind
{
    Text,
    Number,
    Date,
    DateTime,
}

/// <summary>Một phần (bảng) của tài liệu: xlsx = một trang tính, pdf = một bảng có tiêu đề.</summary>
public sealed record DocumentSection(string Title, ExportTable Table, IReadOnlyList<CellKind>? Kinds = null);

/// <summary>Tài liệu dạng bảng: tiêu đề, dòng mô tả (kỳ, bộ lọc, người xuất…), các phần.</summary>
public sealed record TabularDocument(string Title, IReadOnlyList<string> Notes, IReadOnlyList<DocumentSection> Sections)
{
    /// <summary>Có = trình bày theo thể thức văn bản hành chính (NĐ 30/2020); không = bảng dữ liệu đơn giản (vd tệp lỗi nhập).</summary>
    public ReportHeader? Header { get; init; }

    /// <summary>Có = xlsx chỉ gồm dòng tiêu đề cột (dòng 1) và dữ liệu, không tiêu đề/ghi chú – tệp để hệ thống khác nhập (vd tệp chi lương ngân hàng).</summary>
    public bool DataOnly { get; init; }
}

/// <summary>Định dạng tệp xuất.</summary>
public enum ExportFormat
{
    Csv,
    Xlsx,
    Pdf,
}

public static class ExportFormats
{
    /// <summary>Đọc tham số Format (csv|xlsx|pdf, không phân biệt hoa thường); trống = <paramref name="fallback"/>.</summary>
    public static bool TryParse(string? value, ExportFormat fallback, out ExportFormat format)
    {
        format = fallback;
        if (string.IsNullOrWhiteSpace(value)) return true;
        return Enum.TryParse(value.Trim(), ignoreCase: true, out format) && Enum.IsDefined(format);
    }

    public static string Extension(ExportFormat format) => format.ToString().ToLowerInvariant();

    public static string ContentType(ExportFormat format) => format switch
    {
        ExportFormat.Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ExportFormat.Pdf => "application/pdf",
        _ => "text/csv; charset=utf-8",
    };
}

/// <summary>Dựng tệp xlsx/pdf/csv từ tài liệu bảng (Infrastructure).</summary>
public interface ITabularDocumentWriter
{
    byte[] Write(TabularDocument document, ExportFormat format);
}

/// <summary>Đọc trang tính đầu của tệp xlsx thành các dòng (số dòng trong tệp, giá trị dạng chuỗi) – nhập dữ liệu theo mẫu (Infrastructure).</summary>
public interface ISpreadsheetReader
{
    /// <exception cref="InvalidDataException">Tệp không phải xlsx hợp lệ.</exception>
    IReadOnlyList<(int Line, string[] Fields)> ReadFirstSheet(Stream content);

    /// <summary>Mẫu nhập xlsx: dòng tiêu đề (cột bắt buộc in đậm, có ghi chú mô tả) + trang "Hướng dẫn".</summary>
    byte[] Template(string title, IReadOnlyList<(string Name, bool Required, string? Description)> columns);
}

/// <summary>Một cột của danh sách xuất: tiêu đề tiếng Việt, cách lấy giá trị, kiểu ô.</summary>
/// <param name="RefKind">Cột tham chiếu: giá trị là mã (Guid) của thực thể loại này – bộ xuất tra tên qua <see cref="IExportNameLookup"/> (không tìm thấy → giữ mã).</param>
public sealed record ListExportColumn<T>(string Header, Func<T, object?> Value, CellKind Kind = CellKind.Text, string? RefKind = null);

/// <summary>
/// Xuất một danh sách bằng CHÍNH truy vấn danh sách (qua pipeline: cùng quyền, phạm vi, lọc như màn hình – FR-SYS-006, FR-IAM-004/005): lật từng trang
/// tối đa 200 dòng cho tới đủ <c>maxRows</c> + 1. Không viết truy vấn riêng nên không thể lệch phạm vi so với danh sách.
/// </summary>
public sealed class ListExportHandler<T>(
    ISender sender,
    string exportType,
    string requiredPermission,
    IReadOnlyList<string> filters,
    Func<ExportFilters, PageRequest, Result<IRequest<Result<PagedResult<T>>>>> build,
    IReadOnlyList<ListExportColumn<T>> columns,
    IEnumerable<IExportNameLookup>? lookups = null) : IExportHandler, ITypedExport
{
    public string ExportType => exportType;

    public string RequiredPermission => requiredPermission;

    public IReadOnlyList<string> Filters => filters;

    public bool SupportsColumnFilters => true;

    public IReadOnlyList<CellKind> Kinds => columns.Select(c => c.Kind).ToList();

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        // Một lần lấy tối đa maxRows + 1 dòng (dòng thừa để SYS báo vượt giới hạn).
        var request = build(filters, PageRequest.ForExport(maxRows + 1, filters.Text("Sort_By"), filters.Columns));
        if (request.IsFailure) return request.Error;
        var result = await sender.Send(request.Value, cancellationToken);
        if (result.IsFailure) return result.Error;
        var rows = result.Value.Items.Select(item => (IReadOnlyList<string?>)columns.Select(c => ListExportValues.Format(c.Value(item), c.Kind)).ToList()).ToList();
        await ExportNames.ResolveAsync(rows, columns.Select(c => c.RefKind).ToList(), lookups, cancellationToken);
        return new ExportTable(columns.Select(c => c.Header).ToList(), rows);
    }
}

/// <summary>Danh sách không phân trang (trả mảng): một lần gọi truy vấn danh sách.</summary>
public sealed class ArrayListExportHandler<T>(
    ISender sender,
    string exportType,
    string requiredPermission,
    IReadOnlyList<string> filters,
    Func<ExportFilters, Result<IRequest<Result<IReadOnlyList<T>>>>> build,
    IReadOnlyList<ListExportColumn<T>> columns,
    IEnumerable<IExportNameLookup>? lookups = null) : IExportHandler, ITypedExport
{
    public string ExportType => exportType;

    public string RequiredPermission => requiredPermission;

    public IReadOnlyList<string> Filters => filters;

    public IReadOnlyList<CellKind> Kinds => columns.Select(c => c.Kind).ToList();

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var request = build(filters);
        if (request.IsFailure) return request.Error;
        var result = await sender.Send(request.Value, cancellationToken);
        if (result.IsFailure) return result.Error;
        var rows = result.Value.Take(maxRows + 1)
            .Select(item => (IReadOnlyList<string?>)columns.Select(c => ListExportValues.Format(c.Value(item), c.Kind)).ToList()).ToList();
        await ExportNames.ResolveAsync(rows, columns.Select(c => c.RefKind).ToList(), lookups, cancellationToken);
        return new ExportTable(columns.Select(c => c.Header).ToList(), rows);
    }
}

/// <summary>Bộ xuất khai báo kiểu ô từng cột (xlsx ghi số/ngày đúng kiểu).</summary>
public interface ITypedExport
{
    IReadOnlyList<CellKind> Kinds { get; }
}

public static class ListExportValues
{
    /// <summary>Chuẩn hóa giá trị ô: số theo InvariantCulture, ngày yyyy-MM-dd, ngày giờ theo giờ Việt Nam yyyy-MM-dd HH:mm, bool Có/Không.</summary>
    public static string? Format(object? value, CellKind kind) => value switch
    {
        null => null,
        string s => s,
        bool b => b ? "Có" : "Không",
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset t => TimeZoneInfo.ConvertTime(t, Ems.SharedKernel.Time.EmsTime.Vietnam).ToString(kind == CellKind.Date ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm",
            CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}

/// <summary>Đăng ký bộ xuất danh sách (dùng trong DependencyInjection của từng phân hệ).</summary>
public static class ListExports
{
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddListExport<T>(this Microsoft.Extensions.DependencyInjection.IServiceCollection services,
        string type, string permission, IReadOnlyList<string> filters, Func<ExportFilters, PageRequest, Result<IRequest<Result<PagedResult<T>>>>> build,
        params ListExportColumn<T>[] columns) =>
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped<IExportHandler>(services,
            sp => new ListExportHandler<T>((ISender)sp.GetService(typeof(ISender))!, type, permission, filters, build, columns,
                (IEnumerable<IExportNameLookup>?)sp.GetService(typeof(IEnumerable<IExportNameLookup>))));

    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddArrayExport<T>(this Microsoft.Extensions.DependencyInjection.IServiceCollection services,
        string type, string permission, IReadOnlyList<string> filters, Func<ExportFilters, Result<IRequest<Result<IReadOnlyList<T>>>>> build,
        params ListExportColumn<T>[] columns) =>
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped<IExportHandler>(services,
            sp => new ArrayListExportHandler<T>((ISender)sp.GetService(typeof(ISender))!, type, permission, filters, build, columns,
                (IEnumerable<IExportNameLookup>?)sp.GetService(typeof(IEnumerable<IExportNameLookup>))));

    /// <summary>Gói truy vấn danh sách thành kết quả thành công (dùng trong hàm dựng truy vấn).</summary>
    public static Result<IRequest<Result<PagedResult<T>>>> Paged<T>(IRequest<Result<PagedResult<T>>> request) => Result.Success(request);

    public static Result<IRequest<Result<IReadOnlyList<T>>>> Array<T>(IRequest<Result<IReadOnlyList<T>>> request) => Result.Success(request);

    public static ListExportColumn<T> Col<T>(string header, Func<T, object?> value, CellKind kind = CellKind.Text) => new(header, value, kind);

    /// <summary>Cột tham chiếu: giá trị là mã (Guid) – xuất ra tên theo <paramref name="refKind"/> (<see cref="RefKinds"/>).</summary>
    public static ListExportColumn<T> Ref<T>(string header, Func<T, Guid?> id, string refKind) => new(header, x => id(x), CellKind.Text, refKind);
}

/// <summary>
/// Tra tên hiển thị của một loại thực thể (để tệp xuất hiện tên thay cho mã). Phân hệ sở hữu thực thể đăng ký (lọc theo công ty hiện tại như mọi truy vấn).
/// </summary>
public interface IExportNameLookup
{
    /// <summary>Một trong <see cref="RefKinds"/>.</summary>
    string Kind { get; }

    Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}

/// <summary>Loại tham chiếu dùng chung giữa các phân hệ (phân hệ sở hữu ghi trong ngoặc).</summary>
public static class RefKinds
{
    public const string User = "User";                       // IAM – tài khoản (họ tên nhân viên nếu có, không thì tên đăng nhập)
    public const string Employee = "Employee";               // HR – "Mã – Họ tên"
    public const string CredentialType = "Credential_Type";  // HR (CER)
    public const string Department = "Department";           // ORG
    public const string Branch = "Branch";                   // ORG
    public const string Position = "Position";               // ORG
    public const string TrainingCourse = "Training_Course";  // TRN
    public const string Warehouse = "Warehouse";             // INV
    public const string Item = "Item";                       // INV
    public const string Partner = "Partner";                 // PUR (đối tác dùng chung: nhà cung cấp, khách hàng)
    public const string Equipment = "Equipment";             // AST
    public const string EquipmentType = "Equipment_Type";    // AST
    public const string WorkShift = "Work_Shift";            // TIME
    public const string Project = "Project";                 // PRJ
    public const string ProjectTask = "Project_Task";        // PRJ
    public const string Customer = "Customer";               // CRM
    public const string Company = "Company";                 // ORG – tên công ty (phần đầu văn bản)
}

public static class ExportNames
{
    /// <summary>Thay mã bằng tên ở các cột tham chiếu (mỗi loại một lần tra). Loại chưa có bộ tra hoặc mã không tìm thấy → giữ nguyên mã.</summary>
    public static async Task ResolveAsync(IReadOnlyList<IReadOnlyList<string?>> rows, IReadOnlyList<string?> kinds, IEnumerable<IExportNameLookup>? lookups,
        CancellationToken cancellationToken)
    {
        if (lookups is null || rows.Count == 0 || kinds.All(k => k is null)) return;
        var available = lookups.ToList();
        foreach (var group in kinds.Select((kind, index) => (kind, index)).Where(x => x.kind is not null).GroupBy(x => x.kind!))
        {
            var lookup = available.FirstOrDefault(l => l.Kind == group.Key);
            if (lookup is null) continue;
            var ids = rows.SelectMany(r => group.Select(g => g.index < r.Count && Guid.TryParse(r[g.index], out var id) ? id : Guid.Empty))
                .Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0) continue;
            var names = await lookup.NamesAsync(ids, cancellationToken);
            foreach (var row in rows)
                if (row is IList<string?> cells)
                    foreach (var (_, index) in group)
                        if (index < cells.Count && Guid.TryParse(cells[index], out var id) && names.TryGetValue(id, out var name))
                            cells[index] = name;
        }
    }

    /// <summary>Đăng ký bộ tra tên (phân hệ sở hữu thực thể gọi trong DependencyInjection).</summary>
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddExportNameLookup<TService>(
        this Microsoft.Extensions.DependencyInjection.IServiceCollection services, string kind,
        Func<TService, IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, string>>> names) where TService : notnull =>
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped<IExportNameLookup>(services,
            sp => new DelegateNameLookup(kind, (ids, ct) => names((TService)sp.GetService(typeof(TService))!, ids, ct)));

    private sealed class DelegateNameLookup(string kind, Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, string>>> names)
        : IExportNameLookup
    {
        public string Kind => kind;

        public Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) => names(ids, cancellationToken);
    }
}

/// <summary>
/// Thể thức văn bản hành chính (Nghị định 30/2020/NĐ-CP – quyết định chủ dự án 2026-11-28) cho báo cáo và danh sách xuất: phần đầu (cơ quan chủ quản, cơ quan
/// ban hành, Quốc hiệu – Tiêu ngữ, số/ký hiệu, địa danh – ngày tháng), tên loại + trích yếu, nơi nhận, khối chữ ký (người lập + thủ trưởng).
/// </summary>
/// <param name="DocumentType">Tên loại văn bản in hoa: "BÁO CÁO" (báo cáo) hoặc "DANH SÁCH" (danh sách xuất).</param>
/// <param name="TypeCode">Chữ viết tắt tên loại trong ký hiệu: BC, DS.</param>
public sealed record ReportHeader(string? ParentOrganization, string Organization, string? OrganizationAbbreviation, string Place, DateOnly Date,
    string DocumentType, string TypeCode, IReadOnlyList<string> Recipients, string? PreparerName, string? SignerAuthority, string SignerTitle);

/// <summary>Cấu hình "Reports" (sửa ở Cấu hình hệ thống → Văn bản báo cáo).</summary>
public sealed class ReportHeaderOptions
{
    public const string SectionName = "Reports";

    /// <summary>Tên cơ quan, tổ chức chủ quản trực tiếp (vd "SỞ Y TẾ …"); trống = không in dòng này.</summary>
    public string? ParentOrganization { get; set; }

    /// <summary>Tên cơ quan ban hành; trống = tên công ty trong EMS.</summary>
    public string? OrganizationName { get; set; }

    /// <summary>Chữ viết tắt tên cơ quan trong ký hiệu văn bản (vd "BV" → Số: …/BC-BV).</summary>
    public string? OrganizationAbbreviation { get; set; }

    /// <summary>Địa danh ghi trước ngày tháng (vd "Hà Nội").</summary>
    public string? Place { get; set; }

    /// <summary>Thẩm quyền ký trên chức danh (vd "KT. GIÁM ĐỐC", "TL. GIÁM ĐỐC"); trống = ký trực tiếp.</summary>
    public string? SignerAuthority { get; set; }

    public string SignerTitle { get; set; } = "GIÁM ĐỐC";

    /// <summary>Nơi nhận, phân cách bằng dấu chấm phẩy.</summary>
    public string Recipients { get; set; } = "Ban Giám đốc;Lưu: VT";
}

/// <summary>Dựng phần đầu/khối ký theo cấu hình "Reports", công ty và người đang xuất (Infrastructure).</summary>
public interface IReportHeaderBuilder
{
    Task<ReportHeader> BuildAsync(string documentType, string typeCode, CancellationToken cancellationToken);
}

public static class ReportDocumentTypes
{
    public const string Report = "BÁO CÁO";
    public const string List = "DANH SÁCH";
}
