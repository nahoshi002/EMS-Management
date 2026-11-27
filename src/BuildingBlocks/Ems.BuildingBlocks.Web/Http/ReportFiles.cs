using Ems.BuildingBlocks.Application.Exports;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.BuildingBlocks.Web.Http;

/// <summary>
/// Trả báo cáo theo tham số Format (quyết định 2026-11-23): trống/json → JSON (màn hình); csv → CSV như trước (một phần theo Section); xlsx → mỗi phần một
/// trang tính; pdf → các phần nối tiếp, A4 ngang. Báo cáo đã qua kiểm quyền/phạm vi ở truy vấn – đây chỉ đổi định dạng.
/// </summary>
public static class ReportFiles
{
    /// <summary>Đọc Format: null = JSON; lỗi = giá trị không hỗ trợ.</summary>
    public static bool TryParse(string? format, out ExportFormat? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(format) || format.Equals("json", StringComparison.OrdinalIgnoreCase)) return true;
        if (!ExportFormats.TryParse(format, ExportFormat.Csv, out var f)) return false;
        parsed = f;
        return true;
    }

    public static IResult Invalid(HttpContext http) =>
        ProblemFactory.ToProblem(http, Ems.SharedKernel.Results.Error.Validation("Format", "Format phải là json, csv, xlsx hoặc pdf."));

    /// <param name="csv">Tệp CSV hiện có (giữ nguyên cho người dùng/tích hợp cũ).</param>
    /// <param name="document">Toàn bộ báo cáo dạng bảng cho xlsx/pdf.</param>
    /// <param name="fileBase">Tên tệp không đuôi (vd bao-cao-nhan-su-20261123).</param>
    public static IResult File(HttpContext http, ExportFormat format, Func<byte[]> csv, Func<TabularDocument> document, string fileBase)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (format == ExportFormat.Csv) return Results.File(csv(), ExportFormats.ContentType(format), $"{fileBase}.csv");
        return new DocumentFileResult(format, document, $"{fileBase}.{ExportFormats.Extension(format)}");
    }

    /// <summary>xlsx/pdf trình bày theo thể thức văn bản "BÁO CÁO" (NĐ 30/2020 – 2026-11-28): phần đầu, khối ký dựng lúc trả tệp.</summary>
    private sealed class DocumentFileResult(ExportFormat format, Func<TabularDocument> build, string fileName) : IResult
    {
        public async Task ExecuteAsync(HttpContext http)
        {
            var header = await http.RequestServices.GetRequiredService<IReportHeaderBuilder>()
                .BuildAsync(ReportDocumentTypes.Report, "BC", http.RequestAborted);
            var document = build() with { Header = header };
            var bytes = http.RequestServices.GetRequiredService<ITabularDocumentWriter>().Write(document, format);
            await Results.File(bytes, ExportFormats.ContentType(format), fileName).ExecuteAsync(http);
        }
    }
}
