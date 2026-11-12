namespace Ems.BuildingBlocks.Application.Imports;

/// <summary>Một cột trong mẫu nhập (FR-SYS-006 "Cung cấp mẫu nhập").</summary>
public sealed record ImportColumn(string Name, bool Required, string Description);

/// <summary>Một dòng dữ liệu của tệp nhập; <see cref="LineNumber"/> là số dòng trong tệp (dòng tiêu đề = 1).</summary>
public sealed record ImportRow(int LineNumber, IReadOnlyDictionary<string, string?> Values)
{
    public string? this[string column] => Values.TryGetValue(column, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}

/// <summary>Kết quả kiểm tra/ghi một dòng – rỗng lỗi nghĩa là hợp lệ (hoặc đã ghi).</summary>
public sealed record ImportRowResult(int LineNumber, IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;

    public static ImportRowResult Ok(int line) => new(line, []);
}

/// <summary>
/// Bộ nhập cho một loại lô (Import_Batch_Type). Phân hệ sở hữu dữ liệu cài đặt và đăng ký (vd HR → "Employee");
/// SYS quản lý lô, tệp, trạng thái, tệp lỗi. Mỗi dòng áp đúng quy tắc tạo hồ sơ của phân hệ – không đi tắt.
/// </summary>
public interface IImportHandler
{
    /// <summary>Tên loại lô = tên thực thể trong sổ 06 (vd "Employee").</summary>
    string ImportType { get; }

    /// <summary>Quyền nghiệp vụ người nhập phải có ngoài quyền nhập của SYS (vd HR.Employee.Create).</summary>
    string RequiredPermission { get; }

    IReadOnlyList<ImportColumn> Columns { get; }

    /// <summary>Kiểm tra trước ghi, không ghi gì (FR-SYS-006). Trả một kết quả cho mỗi dòng.</summary>
    Task<IReadOnlyList<ImportRowResult>> ValidateAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kiểm tra lại và ghi các dòng hợp lệ trong một transaction của phân hệ. Dòng đã tồn tại (theo khóa nghiệp vụ) báo lỗi trùng,
    /// không tạo bản ghi thứ hai – nạp lại cùng dữ liệu là an toàn.
    /// </summary>
    Task<IReadOnlyList<ImportRowResult>> ImportAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default);
}
