using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

/// <summary>
/// Ảnh đại diện nhân viên (chốt 2026-11-14): áp dụng ngay, mỗi nhân viên tối đa một ảnh Active; ảnh cũ chuyển Replaced/Removed – giữ làm lịch sử, không xóa cứng.
/// Chỉ nhận JPEG/PNG/WebP (kiểm tra chữ ký tệp), tối đa <see cref="MaxBytes"/>.
/// </summary>
public sealed partial class EmployeePhoto
{
    public const int MaxBytes = 2 * 1024 * 1024;

    public static EmployeePhoto Create(Guid companyId, Guid employeeId, string storageKey, string contentType, long sizeBytes)
    {
        Guard.Against(sizeBytes is <= 0 or > MaxBytes, PhotoErrors.TooLarge);
        return new EmployeePhoto
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            StorageKey = Guard.Required(storageKey, "storageKey", 200),
            ContentType = Guard.Required(contentType, "contentType", 50),
            SizeBytes = (int)sizeBytes,
            Status = EmployeePhotoStatus.Active,
        };
    }

    public void Replace() => Status = EmployeePhotoStatus.Replaced;

    public void Remove(string? reason)
    {
        Status = EmployeePhotoStatus.Removed;
        Note = Guard.Optional(reason, "reason", 500);
    }

    /// <summary>Nhận diện kiểu ảnh theo chữ ký đầu tệp (không tin phần mở rộng hay Content-Type của trình duyệt); null nếu không phải JPEG/PNG/WebP.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return "image/jpeg";
        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}

public static class PhotoErrors
{
    public static readonly Error TooLarge = Error.Validation("file", "Ảnh tối đa 2 MB.");
    public static readonly Error NotImage = Error.Validation("file", "Chỉ nhận ảnh JPEG, PNG hoặc WebP.");
    public static readonly Error NoEmployee = Error.Conflict("HR_PHOTO_NO_EMPLOYEE", "Tài khoản chưa gắn hồ sơ nhân viên nên không có ảnh đại diện.");
    public static readonly Error NoPhoto = Error.NotFound("HR_PHOTO_NOT_FOUND", "Nhân viên chưa có ảnh đại diện.");
}
