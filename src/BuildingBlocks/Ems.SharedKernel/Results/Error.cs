namespace Ems.SharedKernel.Results;

/// <summary>Loại lỗi; tầng API quy đổi sang mã HTTP (tài liệu 03 mục 9).</summary>
public enum ErrorType
{
    Failure = 0,
    /// <summary>400 dữ liệu sai.</summary>
    Validation,
    /// <summary>401 chưa xác thực.</summary>
    Unauthorized,
    /// <summary>403 ngoài quyền.</summary>
    Forbidden,
    /// <summary>404 không thấy trong phạm vi.</summary>
    NotFound,
    /// <summary>409 xung đột trạng thái nghiệp vụ hoặc trùng khóa.</summary>
    Conflict,
    /// <summary>412 phiên bản hồ sơ đã cũ (If-Match không khớp Row_Version).</summary>
    PreconditionFailed,
    /// <summary>422 vi phạm quy tắc nghiệp vụ.</summary>
    BusinessRule,
    /// <summary>428 thiếu If-Match.</summary>
    PreconditionRequired,
    /// <summary>429 vượt hạn mức sử dụng (vd số câu hỏi trợ lý AI mỗi ngày).</summary>
    TooManyRequests,
    /// <summary>503 dịch vụ ngoài tạm thời không dùng được (vd Claude API lỗi).</summary>
    ServiceUnavailable,
}

/// <summary>Lỗi có mã nghiệp vụ ổn định (vd <c>ORG_DEPARTMENT_CYCLE</c>).</summary>
public sealed record Error(string Code, string Message, ErrorType Type = ErrorType.Failure)
{
    public static readonly Error None = new(string.Empty, string.Empty);

    /// <summary>Lỗi theo từng trường, khóa là tên trường camelCase.</summary>
    public IReadOnlyDictionary<string, string[]>? FieldErrors { get; init; }

    /// <summary>
    /// Loại tài nguyên (tên thực thể, vd "Employee", "PayrollPeriod") của lỗi 404 – chỉ dùng nội bộ (LN-C17: pipeline ghi "Access_Denied" khi hồ sơ có thật
    /// nhưng ngoài phạm vi). KHÔNG trả ra API: ProblemFactory chỉ đọc Code/Message/Type/FieldErrors.
    /// </summary>
    public string? ResourceType { get; init; }

    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);

    public static Error Validation(string code, string message, IReadOnlyDictionary<string, string[]>? fieldErrors = null) =>
        new(code, message, ErrorType.Validation) { FieldErrors = fieldErrors };

    public static Error Validation(string field, string message) =>
        Validation("VALIDATION_FAILED", message, new Dictionary<string, string[]> { [field] = [message] });

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);
    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
    public static Error PreconditionFailed(string code, string message) => new(code, message, ErrorType.PreconditionFailed);
    public static Error PreconditionRequired(string code, string message) => new(code, message, ErrorType.PreconditionRequired);
    public static Error BusinessRule(string code, string message) => new(code, message, ErrorType.BusinessRule);
}
