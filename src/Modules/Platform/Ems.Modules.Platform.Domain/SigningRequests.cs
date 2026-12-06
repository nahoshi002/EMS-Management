using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// Lượt ký số VNPT SmartCA (2026-11-28, chủ dự án): Pending → Waiting_Confirm → Signed / Rejected / Expired / Failed. Số định danh người ký chỉ giữ
/// (đã mã hóa) tới khi lượt ký kết thúc – mọi trạng thái kết thúc đều xóa nó.
/// </summary>
public sealed partial class SigningRequest
{

    public static SigningRequest Create(Guid companyId, string sourceType, Guid? sourceId, string fileName, string inputFileKey, string displayCode,
        string? description, string signerProtected) => new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            SourceType = Guard.Required(sourceType, "sourceType", 50),
            SourceId = sourceId,
            FileName = Guard.Required(Path.GetFileName(fileName), "fileName", 300),
            InputFileKey = Guard.Required(inputFileKey, "inputFileKey", 500),
            DisplayCode = Guard.Required(displayCode, "displayCode", 50),
            Description = description is { Length: > 500 } ? description[..500] : description,
            SignerProtected = Guard.Required(signerProtected, "signerProtected", 1000),
            Status = SigningRequestStatus.Pending,
        };

    public bool IsActive => Status is SigningRequestStatus.Pending or SigningRequestStatus.Waiting_Confirm;

    /// <summary>
    /// Một Worker nhận lượt ký (lưu với Row_Version – Worker khác nhận trùng sẽ lỗi tranh chấp và bỏ qua). <paramref name="until"/>: quá thời điểm này mà
    /// lượt vẫn chưa kết thúc thì coi là bị gián đoạn.
    /// </summary>
    public void Claim(DateTimeOffset until)
    {
        Guard.Against(Status != SigningRequestStatus.Pending || ExpiresAt is not null, SigningErrors.NotActive);
        ExpiresAt = until;
    }

    public bool IsClaimed => ExpiresAt is not null;

    /// <summary>Đã gửi yêu cầu ký tới CA, chờ người ký xác nhận trên app.</summary>
    public void WaitForConfirmation(string providerTransactionId, string signerName, string certificateSerial, DateTimeOffset expiresAt)
    {
        Guard.Against(Status != SigningRequestStatus.Pending, SigningErrors.NotActive);
        ProviderTransactionId = Guard.Required(providerTransactionId, "providerTransactionId", 100);
        SignerName = Cut(signerName, 300);
        CertificateSerial = Cut(certificateSerial, 100);
        ExpiresAt = expiresAt;
        Status = SigningRequestStatus.Waiting_Confirm;
    }

    public void Complete(string outputFileKey, DateTimeOffset now)
    {
        Guard.Against(Status != SigningRequestStatus.Waiting_Confirm, SigningErrors.NotActive);
        OutputFileKey = Guard.Required(outputFileKey, "outputFileKey", 500);
        Finish(SigningRequestStatus.Signed, null, now);
    }

    /// <summary>Kết thúc không ký được (Rejected, Expired, Failed). Lượt đã kết thúc thì giữ nguyên (gọi lặp an toàn).</summary>
    public void Stop(SigningRequestStatus status, string error, DateTimeOffset now)
    {
        Guard.Against(status is not (SigningRequestStatus.Rejected or SigningRequestStatus.Expired or SigningRequestStatus.Failed), SigningErrors.NotActive);
        if (!IsActive) return;
        Finish(status, Cut(error, 1000), now);
    }

    /// <summary>Tệp đã ký nhưng hồ sơ nguồn không nhận được (vd văn bản đã đổi trạng thái): ghi lỗi, vẫn giữ bản đã ký để tải lại.</summary>
    public void NoteSourceError(string error) => Error = Cut(error, 1000);

    private void Finish(SigningRequestStatus status, string? error, DateTimeOffset now)
    {
        Status = status;
        Error = error;
        CompletedAt = now;
        SignerProtected = null;
    }

    private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;
}

public static class SigningErrors
{
    public static readonly Error NotActive = Error.Conflict("SIGNING_NOT_ACTIVE", "Lượt ký số đã kết thúc hoặc chưa sẵn sàng cho bước này.");
    public static readonly Error Disabled = Error.BusinessRule("SIGNING_DISABLED",
        "Chưa cấu hình ký số VNPT SmartCA (Cấu hình hệ thống → Ký số VNPT SmartCA).");
    public static readonly Error NeedsMasterKey = Error.BusinessRule("SIGNING_MASTER_KEY_REQUIRED",
        "Máy chủ chưa đặt khóa chủ Settings__MasterKey – không giữ an toàn được số định danh người ký trong lúc ký.");
    public static readonly Error NotPdf = Error.Validation("SIGNING_NOT_PDF", "Chỉ ký số được tệp PDF. Hãy chuyển tệp sang PDF rồi tải lên phiên bản mới.", null);
    public static readonly Error FileTooLarge = Error.Validation("SIGNING_FILE_TOO_LARGE", "Tệp PDF tối đa 20 MB.", null);
    public static readonly Error SignerIdInvalid = Error.Validation("signerIdNumber",
        "Số định danh SmartCA là số CCCD/CMND/hộ chiếu/mã số thuế (6–20 ký tự chữ số, chữ cái hoặc gạch ngang).");
    public static readonly Error SignerNotEmployee = Error.Forbidden("SIGNING_SIGNER_NOT_EMPLOYEE",
        "Tài khoản chưa gắn hồ sơ nhân viên có số CCCD – không ký số được. Liên hệ Nhân sự bổ sung hồ sơ.");
    public static readonly Error SignerNotSelf = Error.Forbidden("SIGNING_SIGNER_NOT_SELF",
        "Chỉ ký số được bằng số định danh của chính bạn (số CCCD trên hồ sơ nhân viên).");
    public static readonly Error AlreadyActive = Error.Conflict("SIGNING_ALREADY_ACTIVE",
        "Đang có một lượt ký số chờ xác nhận cho hồ sơ này – xác nhận hoặc đợi lượt đó kết thúc.");
}
