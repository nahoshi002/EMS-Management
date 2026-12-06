using Ems.SharedKernel.Banking;

namespace Ems.BuildingBlocks.Application.Banking;

// Kết nối ngân hàng (kế hoạch bước 7 – chủ dự án chốt 2026-12-06): tra tên chủ tài khoản + đẩy lệnh chi lương sang ngân hàng ở trạng thái chờ người có thẩm quyền
// duyệt OTP/token trên cổng ngân hàng + đối soát kết quả. Mỗi ngân hàng chọn kênh: API trực tiếp, qua trung gian, hoặc giả lập (chỉ khi phát triển/kiểm thử).
// Bộ kết nối thật của từng ngân hàng cài IBankConnector khi bệnh viện có hợp đồng + tài liệu + sandbox (NV-05 còn mở phần này).

/// <summary>Kênh kết nối của một ngân hàng (Cấu hình hệ thống → Ngân hàng, khóa Banking:&lt;mã&gt;:Mode).</summary>
public enum BankConnectionMode
{
    Off,
    Direct,
    Aggregator,
    Simulator,
}

/// <summary>Tham số kết nối đọc từ cấu hình (khóa bí mật đã giải mã – chỉ dùng trong máy chủ, không trả ra API).</summary>
public sealed record BankConnectionSettings(string BankCode, BankConnectionMode Mode, string? Provider, string? BaseUrl, string? ClientId, string? ClientSecret,
    string? DebitAccount, int TimeoutSeconds);

/// <summary>Trạng thái kết nối hiện ra màn hình (không có khóa).</summary>
public sealed record BankConnectionStatus(string BankCode, string Mode, string? Provider, bool CanInquireName, bool CanSubmit, string? Problem);

public enum BankInquiryOutcome
{
    Found,
    NotFound,
    NotConfigured,
    Unavailable,
}

public sealed record BankNameInquiry(BankInquiryOutcome Outcome, string? HolderName = null, string? Message = null);

public sealed record BankPaymentLine(string LineReference, string AccountNumber, string HolderName, decimal Amount, string Content);

/// <param name="ClientReference">Mã tham chiếu của EMS – ngân hàng dùng để chống nhận trùng và để EMS hỏi lại trạng thái.</param>
public sealed record BankPaymentOrder(string BankCode, string ClientReference, string Description, IReadOnlyList<BankPaymentLine> Lines)
{
    public decimal Total => Lines.Sum(l => l.Amount);
}

public enum BankSubmitOutcome
{
    /// <summary>Ngân hàng đã nhận lệnh – chờ người có thẩm quyền duyệt trên cổng ngân hàng.</summary>
    Accepted,
    Rejected,
    /// <summary>Chưa gửi được (chưa cấu hình/không có bộ kết nối) – chắc chắn ngân hàng chưa nhận.</summary>
    NotSent,
    /// <summary>Đã gửi nhưng không biết kết quả (mất phản hồi, quá thời gian) – chờ đối soát, KHÔNG tự gửi lại.</summary>
    Unknown,
}

public sealed record BankSubmitResult(BankSubmitOutcome Outcome, string? BankReference = null, string? Message = null);

public enum BankOrderState
{
    /// <summary>Ngân hàng không có lệnh với mã tham chiếu này.</summary>
    NotFound,
    /// <summary>Đã nhận, chờ duyệt/đang xử lý.</summary>
    Pending,
    Completed,
    Rejected,
    /// <summary>Không hỏi được (lỗi kết nối) – giữ nguyên, hỏi lại sau.</summary>
    Unavailable,
}

public sealed record BankLineResult(string LineReference, bool Paid, string? BankReference = null, string? Reason = null);

public sealed record BankStatusResult(BankOrderState State, string? BankReference = null, string? Message = null, IReadOnlyList<BankLineResult>? Lines = null);

/// <summary>
/// Bộ kết nối một ngân hàng (API trực tiếp, <see cref="Key"/> = mã ngân hàng) hoặc một nhà cung cấp trung gian (<see cref="Key"/> = tên nhà cung cấp).
/// Lỗi mạng/quá thời gian ném ngoại lệ – <see cref="IBankGateway"/> đổi thành Unknown/Unavailable.
/// </summary>
public interface IBankConnector
{
    BankConnectionMode Kind { get; }

    string Key { get; }

    bool CanInquireName { get; }

    bool CanSubmit { get; }

    Task<BankNameInquiry> InquireNameAsync(BankConnectionSettings settings, string accountNumber, CancellationToken cancellationToken);

    Task<BankSubmitResult> SubmitAsync(BankConnectionSettings settings, BankPaymentOrder order, CancellationToken cancellationToken);

    Task<BankStatusResult> GetStatusAsync(BankConnectionSettings settings, string clientReference, CancellationToken cancellationToken);
}

/// <summary>Cửa vào duy nhất các phân hệ dùng để gọi ngân hàng (chọn bộ kết nối theo cấu hình). Không gọi bên trong transaction CSDL (quy tắc 8).</summary>
public interface IBankGateway
{
    BankConnectionStatus Status(string bankCode);

    Task<BankNameInquiry> InquireNameAsync(string bankCode, string accountNumber, CancellationToken cancellationToken = default);

    Task<BankSubmitResult> SubmitAsync(BankPaymentOrder order, CancellationToken cancellationToken = default);

    Task<BankStatusResult> GetStatusAsync(string bankCode, string clientReference, CancellationToken cancellationToken = default);
}
