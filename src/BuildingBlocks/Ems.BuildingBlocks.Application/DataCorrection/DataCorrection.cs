using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.DataCorrection;

// Công cụ quản trị dữ liệu vượt quyền (chốt 2026-11-28, ADR-0009): mỗi phân hệ đăng ký một nguồn đọc/sửa chung dựa trên metadata EF Core
// của DbContext; quyền, che dữ liệu, tự bảo vệ và nhật ký do SYS (Platform) kiểm. Không có thao tác xóa.

/// <summary>Kiểu giá trị của một trường (để giao diện chọn ô nhập).</summary>
public static class CorrectionKinds
{
    public const string Text = "Text";
    public const string Integer = "Integer";
    public const string Decimal = "Decimal";
    public const string Bool = "Bool";
    public const string Date = "Date";
    public const string DateTime = "DateTime";
    public const string Time = "Time";
    public const string Guid = "Guid";
    public const string Enum = "Enum";
}

/// <summary>Mô tả một bảng của nguồn sửa dữ liệu.</summary>
/// <param name="Key">"Schema.Bảng" – định danh bảng trong công cụ.</param>
/// <param name="ReadOnlyReason">Khác null: chỉ xem (bảng chỉ thêm, không có Row_Version, quản lý ở màn riêng…).</param>
public sealed record CorrectionTable(string Key, string Schema, string Table, string? ReadOnlyReason, IReadOnlyList<CorrectionField> Fields);

/// <param name="Column">Tên cột SQL (giữ tên sổ 06).</param>
/// <param name="Property">Tên thuộc tính EF (nội bộ nguồn).</param>
/// <param name="Options">Giá trị hợp lệ của trường trạng thái/enum.</param>
/// <param name="System">Trường hệ thống (khóa, công ty, dấu vết, Row_Version) – chỉ xem.</param>
public sealed record CorrectionField(string Column, string Property, string Kind, bool Nullable, int? MaxLength, IReadOnlyList<string>? Options,
    bool System);

/// <summary>Một dòng kết quả tìm.</summary>
public sealed record CorrectionRow(Guid Id, IReadOnlyDictionary<string, string?> Values);

/// <summary>Một bản ghi đầy đủ: giá trị theo tên cột (chuỗi bất biến văn hóa: ngày ISO, số dấu chấm, enum theo tên).</summary>
public sealed record CorrectionRecord(Guid Id, string? RowVersion, IReadOnlyDictionary<string, string?> Values);

/// <summary>Nguồn đọc/sửa của một DbContext (một schema). Đăng ký bằng <c>services.AddDataCorrection&lt;TContext&gt;()</c>.</summary>
public interface IDataCorrectionSource
{
    IReadOnlyList<CorrectionTable> Tables { get; }

    /// <summary>Tối đa <paramref name="take"/> dòng: theo Id (nếu là GUID) hoặc chứa chuỗi ở các cột mã/tên; mới nhất trước.</summary>
    Task<IReadOnlyList<CorrectionRow>> SearchAsync(string table, string? search, IReadOnlyList<string> searchColumns, int take,
        CancellationToken cancellationToken = default);

    Task<CorrectionRecord?> GetAsync(string table, Guid id, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string table, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Ghi một dòng nhật ký (vd xem bản ghi ở mức 1) – transaction riêng, không đổi dữ liệu.</summary>
    Task RecordAsync(string table, Guid id, string action, object details, CancellationToken cancellationToken = default);

    /// <summary>
    /// Đặt giá trị (chuỗi theo tên cột, nguồn đổi sang kiểu của cột và kiểm độ dài/bắt buộc/enum) với Row_Version mong đợi, ghi nhật ký <paramref name="action"/> kèm <paramref name="details"/> trong
    /// CÙNG transaction (SQ00). Xung đột phiên bản → ngoại lệ đồng thời (pipeline đổi thành lỗi phiên bản).
    /// </summary>
    Task<Result<CorrectionRecord>> ApplyAsync(string table, Guid id, byte[] rowVersion, IReadOnlyDictionary<string, string?> values,
        string action, object details, CancellationToken cancellationToken = default);
}
