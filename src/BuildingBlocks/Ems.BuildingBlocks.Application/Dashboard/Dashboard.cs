namespace Ems.BuildingBlocks.Application.Dashboard;

// Trang tổng quan (chốt 2026-11-14): ô thống kê hiện TỰ ĐỘNG theo quyền và phạm vi của người gọi (không theo tên vai trò); mỗi phân hệ tự tính ô của mình
// trong tầng Application bằng chính bộ lọc phạm vi của danh sách, nên số trên ô khớp với danh sách mở ra. Máy chủ chỉ trả khóa + số liệu; nhãn nằm ở web (vi.ts).

/// <summary>Mức độ của ô: Info (thông tin), Ok (đạt), Warning (cần chú ý), Danger (quá hạn / lỗi).</summary>
public static class DashboardSeverity
{
    public const string Info = "Info";
    public const string Ok = "Ok";
    public const string Warning = "Warning";
    public const string Danger = "Danger";

    /// <summary>Số &gt; 0 thì ở mức <paramref name="whenAny"/>, bằng 0 thì Ok.</summary>
    public static string When(int value, string whenAny = Warning) => value > 0 ? whenAny : Ok;
}

/// <summary>Một điểm của biểu đồ: <paramref name="Label"/> là khóa (trạng thái, tháng yyyy-MM…) – web dịch nhãn.</summary>
public sealed record DashboardPointDto(string Label, decimal Value);

/// <summary>
/// Một ô thống kê. <paramref name="Key"/> duy nhất toàn hệ thống dạng "MODULE.Ten_O" (vd "CER.Credential_Expiring"); <paramref name="Group"/> là nhóm hiển thị
/// ("Me", "Department", "HR", "FIN"…); <paramref name="Link"/> là đường dẫn web mở danh sách tương ứng (có thể kèm bộ lọc). <paramref name="Series"/> có giá trị
/// thì web vẽ biểu đồ đơn giản; <paramref name="Total"/> là mẫu số khi ô là tỉ lệ (vd ngân sách đã dùng / tổng).
/// </summary>
public sealed record DashboardWidgetDto(string Key, string Group, decimal? Value, string Severity, string? Link, decimal? Total = null,
    IReadOnlyList<DashboardPointDto>? Series = null, string? Unit = null);

/// <summary>Phân hệ đóng góp ô cho trang tổng quan. Chỉ trả ô người gọi có quyền xem; dữ liệu trong phạm vi quyền như danh sách tương ứng.</summary>
public interface IDashboardContributor
{
    /// <summary>Mã phân hệ (để ghi log khi một phân hệ lỗi – các phân hệ khác vẫn hiển thị).</summary>
    string Module { get; }

    Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken);
}

/// <summary>Cấu hình "Dashboard": <see cref="CacheSeconds"/> = giữ kết quả trang tổng quan theo người dùng (0 = luôn tính lại).</summary>
public sealed class DashboardOptions
{
    public const string SectionName = "Dashboard";

    /// <summary>Mặc định 30 giây (tối ưu 2026-11-29): trang chủ gọi mọi phân hệ, số liệu tổng quan trễ tối đa 30 giây là chấp nhận được.</summary>
    public int CacheSeconds { get; set; } = 30;
}
