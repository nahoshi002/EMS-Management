using System.Security.Cryptography;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.TimeAttendance.Domain;

// Chấm công kèm kiểm tra khuôn mặt (kế hoạch bước 5 – chủ dự án chốt 2026-12-06):
// - so khớp trên máy chủ EMS (YuNet + SFace, không dịch vụ đám mây); KHÔNG KHỚP → lượt chờ duyệt, KHÔNG chặn;
// - nhân viên đồng ý xử lý dữ liệu sinh trắc (NĐ 13/2023), tự đăng ký 3 ảnh có thử thách quay đầu; người có quyền duyệt/thu hồi mẫu;
// - bật bằng công tắc trong Cấu hình hệ thống; khi bật, người đã có mẫu phải chụp mặt mỗi lượt; chưa có mẫu → chờ duyệt "chưa đăng ký mặt";
// - chỉ lưu ảnh của lượt chờ duyệt; lượt khớp chỉ lưu điểm.

/// <summary>Lý do chờ duyệt do kiểm tra khuôn mặt (ghép với lý do vị trí bằng dấu phẩy, vd "Outside_Zone,Face_Mismatch").</summary>
public static class FaceReviewReasons
{
    public const string Mismatch = "Face_Mismatch";
    public const string NotEnrolled = "Face_Not_Enrolled";
    public const string LivenessFailed = "Liveness_Failed";

    public static string? Of(MobilePunchFaceResult result) => result switch
    {
        MobilePunchFaceResult.Mismatch => Mismatch,
        MobilePunchFaceResult.Not_Enrolled => NotEnrolled,
        MobilePunchFaceResult.Liveness_Failed => LivenessFailed,
        _ => null,
    };
}

public static class FaceDirections
{
    public const string Left = "Left";
    public const string Right = "Right";
}

/// <summary>Một khuôn mặt đã phân tích: vector đặc trưng (đã chuẩn hóa) và độ lệch mũi so với giữa hai mắt (≈ góc quay đầu).</summary>
/// <param name="Yaw">(mũi.x − giữa hai mắt.x) / khoảng cách hai mắt trên ảnh KHÔNG lật gương: dương = mũi lệch sang phải ảnh = người quay đầu sang TRÁI của họ.</param>
public sealed record AnalyzedFace(float[] Embedding, double Yaw, int WidthPixels);

public enum FaceImageStatus
{
    Ok,
    Unreadable,
    NoFace,
    MultipleFaces,
    TooSmall,
}

public sealed record FaceImageResult(FaceImageStatus Status, AnalyzedFace? Face)
{
    public static FaceImageResult Fail(FaceImageStatus status) => new(status, null);
    public bool IsOk => Status == FaceImageStatus.Ok && Face is not null;
}

/// <summary>Quy tắc so khớp và thử thách quay đầu (thuần, không phụ thuộc OpenCV).</summary>
public static class FaceRules
{
    /// <summary>Ngưỡng cosine mặc định của SFace (OpenCV Zoo: cùng người khi ≥ 0,363).</summary>
    public const double DefaultThreshold = 0.363;

    /// <summary>Ảnh "nhìn thẳng": |yaw| nhỏ hơn mức này.</summary>
    public const double FrontMaxYaw = 0.18;

    /// <summary>Ảnh "quay đầu": |yaw| từ mức này và đúng chiều yêu cầu.</summary>
    public const double TurnMinYaw = 0.22;

    /// <summary>Ảnh quay đầu phải cùng một người với ảnh thẳng (ngưỡng thấp hơn vì góc nghiêng làm giảm độ giống).</summary>
    public const double TurnSamePersonThreshold = 0.25;

    public static double Cosine(float[] a, float[] b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            dot += a[i] * b[i];
            na += a[i] * a[i];
            nb += b[i] * b[i];
        }
        return na == 0 || nb == 0 ? 0 : dot / Math.Sqrt(na * nb);
    }

    public static bool IsFront(AnalyzedFace face) => Math.Abs(face.Yaw) < FrontMaxYaw;

    public static bool TurnedAsAsked(AnalyzedFace face, string direction) =>
        direction == FaceDirections.Left ? face.Yaw >= TurnMinYaw : face.Yaw <= -TurnMinYaw;

    /// <summary>
    /// Thử thách hợp lệ: ảnh thẳng nhìn thẳng, ảnh quay đầu đúng chiều, hai ảnh cùng một người. Không có ảnh quay đầu khi không bắt buộc thử thách → qua.
    /// </summary>
    public static bool PassesChallenge(AnalyzedFace front, FaceImageResult? turn, string? direction, bool required)
    {
        if (!required) return true;
        if (direction is null || turn is not { IsOk: true } || !IsFront(front)) return false;
        return TurnedAsAsked(turn.Face!, direction) && Cosine(front.Embedding, turn.Face!.Embedding) >= TurnSamePersonThreshold;
    }

    /// <summary>
    /// Kết quả kiểm tra khuôn mặt của một lượt chấm (bảng F2–F5 của kế hoạch):
    /// chưa có mẫu đang dùng → Not_Enrolled; ảnh thẳng không đọc được mặt hoặc không qua thử thách → Liveness_Failed;
    /// độ giống cao nhất với các vector mẫu ≥ ngưỡng → Matched, ngược lại Mismatch.
    /// </summary>
    public static (MobilePunchFaceResult Result, double? Score) Evaluate(IReadOnlyList<float[]>? profile, FaceImageResult front, FaceImageResult? turn,
        string? direction, bool challengeRequired, double threshold)
    {
        if (profile is null || profile.Count == 0) return (MobilePunchFaceResult.Not_Enrolled, null);
        if (!front.IsOk) return (MobilePunchFaceResult.Liveness_Failed, null);
        var score = profile.Max(p => Cosine(front.Face!.Embedding, p));
        if (!PassesChallenge(front.Face!, turn, direction, challengeRequired)) return (MobilePunchFaceResult.Liveness_Failed, score);
        return (score >= threshold ? MobilePunchFaceResult.Matched : MobilePunchFaceResult.Mismatch, score);
    }
}

/// <summary>Mã hóa danh sách vector float thành base64 (lưu cột nvarchar(max)) và ngược lại.</summary>
public static class FaceVectors
{
    public static string Encode(IReadOnlyList<float[]> vectors)
    {
        var length = vectors.Count == 0 ? 0 : vectors[0].Length;
        var bytes = new byte[8 + vectors.Count * length * 4];
        BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), vectors.Count);
        BitConverter.TryWriteBytes(bytes.AsSpan(4, 4), length);
        var offset = 8;
        foreach (var v in vectors)
        {
            Guard.Against(v.Length != length, Error.Validation("embedding", "Các vector đặc trưng phải cùng độ dài."));
            Buffer.BlockCopy(v, 0, bytes, offset, length * 4);
            offset += length * 4;
        }
        return Convert.ToBase64String(bytes);
    }

    public static IReadOnlyList<float[]> Decode(string encoded)
    {
        var bytes = Convert.FromBase64String(encoded);
        var count = BitConverter.ToInt32(bytes, 0);
        var length = BitConverter.ToInt32(bytes, 4);
        var result = new List<float[]>(count);
        for (var i = 0; i < count; i++)
        {
            var v = new float[length];
            Buffer.BlockCopy(bytes, 8 + i * length * 4, v, 0, length * 4);
            result.Add(v);
        }
        return result;
    }
}

public static class FaceErrors
{
    public static readonly Error NotConsented = Error.Validation("TIME_FACE_NOT_CONSENTED",
        "Cần đồng ý cho phép xử lý dữ liệu khuôn mặt trước khi đăng ký mặt (Nghị định 13/2023/NĐ-CP).", null);
    public static readonly Error ChallengeInvalid = Error.Validation("TIME_FACE_CHALLENGE_INVALID", "Mã thử thách không hợp lệ, đã dùng hoặc đã hết hạn – thử lại.", null);
    public static readonly Error FaceRequired = Error.Validation("TIME_FACE_REQUIRED",
        "Chấm công bằng khuôn mặt đang bật: cần chụp ảnh khuôn mặt khi chấm công (cập nhật app nếu chưa có nút chụp).", null);
    public static readonly Error EnrollImages = Error.Validation("TIME_FACE_ENROLL_IMAGES",
        "Ảnh đăng ký chưa đạt: mỗi ảnh phải có đúng một khuôn mặt rõ, ảnh 1 và 3 nhìn thẳng, ảnh 2 quay đầu đúng hướng, cùng một người.", null);
    public static readonly Error AnalyzerUnavailable = Error.BusinessRule("TIME_FACE_ANALYZER_UNAVAILABLE",
        "Máy chủ chưa cài mô hình nhận diện khuôn mặt (Face__ModelPath) – báo quản trị hệ thống.");
    public static readonly Error ProfileWrongState = Error.Conflict("TIME_FACE_PROFILE_STATE", "Mẫu khuôn mặt không ở trạng thái cho phép thao tác này.");
    public static readonly Error NoteRequired = Error.Validation("note", "Nhập lý do từ chối hoặc thu hồi.");
    public static readonly Error SelfDecision = Error.Forbidden("TIME_FACE_SELF_DECISION", "Không tự duyệt hoặc thu hồi mẫu khuôn mặt của chính mình.");
    public static readonly Error NoSelfie = Error.NotFound("TIME_FACE_NO_SELFIE", "Lượt chấm này không lưu ảnh (chỉ lưu ảnh của lượt chờ duyệt).");
}

public sealed partial class EmployeeFaceProfile
{
    /// <summary>Nhân viên đăng ký mẫu (chờ duyệt). Mẫu cũ vẫn dùng tới khi mẫu mới được duyệt.</summary>
    public static EmployeeFaceProfile Enroll(Guid companyId, Guid employeeId, IReadOnlyList<float[]> embeddings, string photoKey, double quality) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        EmployeeId = Guard.Required(employeeId, "employeeId"),
        Embedding = FaceVectors.Encode(embeddings),
        PhotoKey = Guard.Required(photoKey, "photoKey", 400),
        Quality = decimal.Round((decimal)Math.Clamp(quality, 0, 1), 4),
        Status = EmployeeFaceProfileStatus.Pending,
    };

    public IReadOnlyList<float[]> Vectors => FaceVectors.Decode(Embedding);

    public bool IsActive => Status == EmployeeFaceProfileStatus.Active;

    /// <summary>Pending → Active.</summary>
    public void Approve(Guid userId, DateTimeOffset at)
    {
        Guard.Against(Status != EmployeeFaceProfileStatus.Pending, FaceErrors.ProfileWrongState);
        Status = EmployeeFaceProfileStatus.Active;
        Decide(userId, at, null);
    }

    /// <summary>Pending → Rejected (bắt buộc lý do).</summary>
    public void Reject(Guid userId, DateTimeOffset at, string note)
    {
        Guard.Against(Status != EmployeeFaceProfileStatus.Pending, FaceErrors.ProfileWrongState);
        Guard.Against(string.IsNullOrWhiteSpace(note), FaceErrors.NoteRequired);
        Status = EmployeeFaceProfileStatus.Rejected;
        Decide(userId, at, note);
    }

    /// <summary>Pending/Active → Revoked: người có quyền thu hồi (bắt buộc lý do), nhân viên rút đồng ý, hoặc mẫu mới được duyệt thay mẫu cũ.</summary>
    public void Revoke(Guid userId, DateTimeOffset at, string note)
    {
        Guard.Against(Status is not (EmployeeFaceProfileStatus.Pending or EmployeeFaceProfileStatus.Active), FaceErrors.ProfileWrongState);
        Guard.Against(string.IsNullOrWhiteSpace(note), FaceErrors.NoteRequired);
        Status = EmployeeFaceProfileStatus.Revoked;
        Decide(userId, at, note);
    }

    private void Decide(Guid userId, DateTimeOffset at, string? note)
    {
        DecidedByUserId = Guard.Required(userId, "userId");
        DecidedAt = at;
        DecisionNote = Guard.Optional(note, "note", 500)?.Trim();
    }
}

public sealed partial class BiometricConsent
{
    /// <summary>Phiên bản văn bản đồng ý hiện hành (đổi nội dung → tăng phiên bản, người dùng đồng ý lại).</summary>
    public const string CurrentTextVersion = "2026-12-06";

    public static BiometricConsent Record(Guid companyId, Guid employeeId, BiometricConsentAction action, string textVersion, DateTimeOffset at, string? deviceInfo) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        EmployeeId = Guard.Required(employeeId, "employeeId"),
        Action = action,
        TextVersion = Guard.Required(textVersion, "textVersion", 20),
        At = at,
        DeviceInfo = Guard.Optional(deviceInfo, "deviceInfo", 200)?.Trim(),
    };
}

public sealed partial class FaceChallenge
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    /// <summary>Thử thách mới: mã ngẫu nhiên 32 byte, hướng quay đầu ngẫu nhiên, hết hạn sau 60 giây.</summary>
    public static FaceChallenge Issue(Guid companyId, Guid employeeId, FaceChallengePurpose purpose, DateTimeOffset now) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        EmployeeId = Guard.Required(employeeId, "employeeId"),
        Nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
        Purpose = purpose,
        Direction = RandomNumberGenerator.GetInt32(2) == 0 ? FaceDirections.Left : FaceDirections.Right,
        ExpiresAt = now + Lifetime,
    };

    /// <summary>Dùng mã một lần: đúng người, đúng mục đích, chưa dùng, chưa hết hạn.</summary>
    public Result Use(Guid employeeId, FaceChallengePurpose purpose, DateTimeOffset now)
    {
        if (EmployeeId != employeeId || Purpose != purpose || UsedAt is not null || now > ExpiresAt) return FaceErrors.ChallengeInvalid;
        UsedAt = now;
        return Result.Success();
    }
}

public sealed partial class MobilePunchFace
{
    public static MobilePunchFace Record(Guid companyId, Guid mobilePunchId, MobilePunchFaceResult result, double? score, string? selfieKey) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        MobilePunchId = Guard.Required(mobilePunchId, "mobilePunchId"),
        Result = result,
        Score = score is { } s ? decimal.Round((decimal)Math.Clamp(s, -1, 1), 4) : null,
        // Chỉ lưu ảnh của lượt chờ duyệt (chốt 2026-12-06) – lượt khớp không giữ ảnh.
        SelfieKey = result == MobilePunchFaceResult.Matched ? null : Guard.Optional(selfieKey, "selfieKey", 400),
    };
}

public sealed partial class MobilePunch
{
    /// <summary>Thêm lý do cần duyệt (vd kiểm tra khuôn mặt không đạt): lượt chuyển/giữ Pending_Review, lý do cũ (ngoài vùng…) được giữ.</summary>
    public void FlagForReview(string reason)
    {
        Guard.Against(Status != MobilePunchStatus.Accepted && Status != MobilePunchStatus.Pending_Review, MobilePunchErrors.NotPending);
        Guard.Against(AttendanceRawId is not null, MobilePunchErrors.NotPending); // đã tạo lượt gốc thì không gắn cờ lại
        var reasons = (ReviewReason ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (!reasons.Contains(reason)) reasons.Add(reason);
        ReviewReason = string.Join(',', reasons);
        Status = MobilePunchStatus.Pending_Review;
    }
}
