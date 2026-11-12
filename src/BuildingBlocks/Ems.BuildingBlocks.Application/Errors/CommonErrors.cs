using System.Text;
using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Errors;

/// <summary>Lỗi dùng chung với mã ổn định.</summary>
public static class CommonErrors
{
    public static readonly Error Unauthenticated =
        Error.Unauthorized("AUTH_REQUIRED", "Phiên đăng nhập không hợp lệ hoặc đã hết hạn.");

    public static readonly Error Forbidden =
        Error.Forbidden("ACCESS_DENIED", "Bạn không có quyền thực hiện thao tác này.");

    /// <summary>412: If-Match không khớp Row_Version hiện tại (BR-DATA-02, NFR-DATA-001).</summary>
    public static readonly Error VersionMismatch =
        Error.PreconditionFailed("VERSION_MISMATCH", "Hồ sơ đã được người khác thay đổi. Hãy tải lại và so sánh trước khi lưu.");

    /// <summary>428: thiếu If-Match.</summary>
    public static readonly Error IfMatchRequired =
        Error.PreconditionRequired("IF_MATCH_REQUIRED", "Thiếu header If-Match chứa phiên bản hồ sơ (ETag).");

    public static Error NotFound(string resource) =>
        Error.NotFound($"{ToCode(resource)}_NOT_FOUND", $"Không tìm thấy {resource} trong phạm vi quyền.");

    public static Error DuplicateCode(string resource, string code) =>
        Error.Conflict($"{ToCode(resource)}_DUPLICATE_CODE", $"Mã '{code}' đã tồn tại trong công ty.");

    public static Error DuplicateKey(string? constraint) =>
        Error.Conflict("DUPLICATE_KEY", constraint is null
            ? "Dữ liệu trùng khóa duy nhất."
            : $"Dữ liệu trùng khóa duy nhất ({constraint}).");

    /// <summary>422: tham chiếu tới bản ghi không tồn tại trong cùng công ty (BR-DATA-01).</summary>
    public static Error ReferenceNotFound(string resource, string field) =>
        new($"{ToCode(resource)}_REFERENCE_NOT_FOUND", $"{resource} được tham chiếu không tồn tại trong công ty.", ErrorType.BusinessRule)
        {
            FieldErrors = new Dictionary<string, string[]> { [field] = [$"{resource} không tồn tại trong công ty."] },
        };

    /// <summary>"EquipmentCertificate" → "EQUIPMENT_CERTIFICATE".</summary>
    public static string ToCode(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1])) sb.Append('_');
            sb.Append(char.ToUpperInvariant(name[i]));
        }
        return sb.ToString();
    }
}
