using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Contracts;

// Ký số VNPT SmartCA (2026-11-28, chủ dự án): Platform giữ lượt ký, gọi CA và nhúng chữ ký vào PDF; phân hệ có hồ sơ (DOC) chỉ yêu cầu ký và nhận tệp đã ký.

/// <param name="SourceType">Loại hồ sơ nguồn (Document, Report).</param>
/// <param name="Pdf">Nội dung PDF (đọc được, tua được).</param>
/// <param name="SignerIdNumber">Số định danh SmartCA người ký nhập (CCCD/CMND/hộ chiếu/MST) – chỉ giữ mã hóa trong lúc ký.</param>
/// <param name="Description">Mô tả giao dịch hiển thị cho người ký.</param>
public sealed record StartSigningRequest(string SourceType, Guid? SourceId, string FileName, Stream Pdf, string SignerIdNumber, string? Description);

/// <summary>Trạng thái một lượt ký cho giao diện (không có số định danh, không có khóa tệp).</summary>
public sealed record SigningRequestInfo(Guid Id, string SourceType, Guid? SourceId, string FileName, string Status, string DisplayCode,
    string? SignerName, string? Error, DateTimeOffset? ExpiresAt, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

public interface IDigitalSigningService
{
    bool IsEnabled { get; }

    /// <summary>Tạo lượt ký (Pending); Worker gửi CA và chờ người ký xác nhận. Một hồ sơ nguồn chỉ có một lượt đang chờ.</summary>
    Task<Result<SigningRequestInfo>> StartAsync(StartSigningRequest request, CancellationToken cancellationToken = default);

    /// <summary>Lượt ký mới nhất của từng hồ sơ nguồn.</summary>
    Task<IReadOnlyList<SigningRequestInfo>> GetLatestAsync(string sourceType, IReadOnlyCollection<Guid> sourceIds, CancellationToken cancellationToken = default);
}

/// <param name="StorageKey">Khóa kho tệp (IFileStore) của bản đã ký.</param>
public sealed record SignedFile(Guid RequestId, Guid SourceId, string StorageKey, string FileName, long SizeBytes, string Sha256, string SignerName,
    Guid RequestedByUserId);

/// <summary>Phân hệ có hồ sơ nhận bản đã ký (vd DOC thêm phiên bản mới). Chạy trong Worker với công ty và người yêu cầu ký; phải idempotent.</summary>
public interface ISigningCompletionHandler
{
    string SourceType { get; }

    Task<Result> OnSignedAsync(SignedFile file, CancellationToken cancellationToken = default);
}

/// <summary>Loại hồ sơ nguồn của lượt ký.</summary>
public static class SigningSources
{
    /// <summary>Văn bản DOC (Source_ID = Document_ID).</summary>
    public const string Document = "Document";

    /// <summary>Báo cáo PDF người dùng tải về rồi ký (không có Source_ID).</summary>
    public const string Report = "Report";
}

/// <summary>Thân yêu cầu ký số: số định danh SmartCA người ký nhập.</summary>
public sealed record SigningStartBody(string? SignerIdNumber);
