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
        Error.NotFound($"{ToCode(resource)}_NOT_FOUND", Texts.F("Không tìm thấy {0} trong phạm vi quyền.", Texts.T(resource))) // mã lỗi từ tên gốc, chỉ dịch câu
            with { ResourceType = resource }; // LN-C17: pipeline dùng để kiểm hồ sơ có thật ngoài phạm vi (không trả ra API)

    public static Error DuplicateCode(string resource, string code) =>
        Error.Conflict($"{ToCode(resource)}_DUPLICATE_CODE", Texts.F("Mã '{0}' đã tồn tại trong công ty.", code));

    /// <summary>
    /// 409 trùng chỉ mục duy nhất. Tên ràng buộc (schema/bảng) KHÔNG đưa vào thông điệp trả về (rà soát bảo mật 2026-11-15 – lộ cấu trúc CSDL);
    /// nơi bắt lỗi ghi tên ràng buộc vào log kèm mã tương quan.
    /// </summary>
    public static Error DuplicateKey(string? constraint) =>
        Error.Conflict("DUPLICATE_KEY", "Dữ liệu trùng với bản ghi đã có (vd trùng mã hoặc số). Kiểm tra lại rồi thử lại.");

    /// <summary>422: tham chiếu tới bản ghi không tồn tại trong cùng công ty (BR-DATA-01).</summary>
    public static Error ReferenceNotFound(string resource, string field) =>
        new($"{ToCode(resource)}_REFERENCE_NOT_FOUND", Texts.F("{0} được tham chiếu không tồn tại trong công ty.", Texts.T(resource)), ErrorType.BusinessRule)
        {
            FieldErrors = new Dictionary<string, string[]> { [field] = [Texts.F("{0} không tồn tại trong công ty.", Texts.T(resource))] },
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
