using Ems.SharedKernel.Domain;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// Tham số cấu hình sửa trên màn hình (quyết định 2026-11-23). Giá trị NULL = không ghi đè (dùng biến môi trường / mặc định) – "xóa" một tham số không
/// xóa dòng. Giá trị bí mật lưu bản đã mã hóa bằng khóa chủ.
/// </summary>
public sealed partial class SystemSetting
{
    public static SystemSetting Create(Guid companyId, string key) =>
        new() { CompanyId = Guard.Required(companyId, "companyId"), Key = Guard.Required(key, "key", 200) };

    public void Set(string? value, bool isSecret)
    {
        Value = value;
        IsSecret = isSecret && value is not null;
    }
}
