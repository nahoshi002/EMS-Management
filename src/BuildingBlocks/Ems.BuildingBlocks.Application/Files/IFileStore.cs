namespace Ems.BuildingBlocks.Application.Files;

/// <summary>Tệp đã lưu: khóa trong kho, SHA-256 (64 ký tự hex thường) và kích thước.</summary>
public sealed record StoredFile(string StorageKey, string Sha256, long SizeBytes);

/// <summary>
/// Kho tệp bằng chứng (ADR-0005, KT-04). Chỉ ghi thêm: không có Overwrite/Delete.
/// Mã ứng dụng không tạo đường dẫn tải trực tiếp; mọi lượt tải đi qua API sau khi kiểm tra quyền (SQ11).
/// </summary>
public interface IFileStore
{
    /// <summary>Lưu nội dung của <paramref name="content"/> (đọc từ vị trí hiện tại tới hết). Cùng nội dung → cùng khóa.</summary>
    Task<StoredFile> PutAsync(Guid companyId, Stream content, CancellationToken cancellationToken = default);

    /// <summary>Mở tệp để đọc; null nếu không có.</summary>
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);
}
