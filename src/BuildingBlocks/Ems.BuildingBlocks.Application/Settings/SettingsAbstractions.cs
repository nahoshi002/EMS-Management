namespace Ems.BuildingBlocks.Application.Settings;

/// <summary>Mã hóa giá trị bí mật của màn hình Cấu hình bằng khóa chủ Settings:MasterKey (Infrastructure).</summary>
public interface ISettingsSecrets
{
    /// <summary>Đã đặt khóa chủ hợp lệ – chưa đặt thì không lưu được giá trị bí mật trên màn hình.</summary>
    bool Available { get; }

    string Protect(string value);

    /// <summary>Giải mã giá trị do <see cref="Protect"/> tạo; null nếu sai khóa hoặc hỏng dữ liệu.</summary>
    string? Unprotect(string protectedValue);
}

/// <summary>Nạp lại cấu hình sau khi lưu (tiến trình hiện tại ngay; tiến trình khác theo chu kỳ kiểm tra).</summary>
public interface ISettingsReloader
{
    void Reload();

    /// <summary>Khóa đang lấy giá trị từ màn hình Cấu hình.</summary>
    IReadOnlyCollection<string> StoredKeys();

    /// <summary>Giá trị cấu hình đang áp dụng (mọi nguồn) của khóa.</summary>
    string? Current(string key);
}
