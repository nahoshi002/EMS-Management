using System.Globalization;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

// Xác thực căn cước công dân (kế hoạch bước 6 – chủ dự án chốt 2026-12-06): đọc QR trên CCCD + ảnh hai mặt; Nhân sự xác nhận qua luồng duyệt
// đề nghị sửa thông tin (FR-HR-008). Số CCCD là trường hạn chế (FR-IAM-005): chỉ chính nhân viên hoặc người có HR.Employee.Identity xem.

/// <summary>Dữ liệu đọc từ QR trên thẻ CCCD.</summary>
public sealed record CccdData(string Number, string? OldNumber, string Name, DateOnly? BirthDate, string? Sex, string? Address, DateOnly? IssueDate,
    string Raw);

/// <summary>
/// Tách chuỗi QR của CCCD gắn chip (mặt trước) và thẻ căn cước mẫu 2024 (QR mặt sau):
/// <c>Số CCCD|Số CMND cũ|Họ tên|Ngày sinh ddMMyyyy|Giới tính|Nơi thường trú|Ngày cấp ddMMyyyy[|trường thêm…]</c>.
/// Phòng thủ: tách theo "|", cần ít nhất 7 trường, cho phép trường rỗng (CMND cũ, ngày cấp), bỏ qua trường thêm, luôn giữ chuỗi gốc.
/// Số CCCD phải đủ 12 chữ số; ngày sai định dạng → lỗi rõ ràng (không đoán).
/// </summary>
public static class CccdQrParser
{
    public static readonly Error TooFewFields = Error.Validation("qr", "Mã QR không đúng định dạng CCCD (thiếu trường).");
    public static readonly Error NumberInvalid = Error.Validation("qr", "Số CCCD trong mã QR phải gồm 12 chữ số.");
    public static readonly Error DateInvalid = Error.Validation("qr", "Ngày trong mã QR CCCD không hợp lệ (ddMMyyyy).");

    public static Result<CccdData> Parse(string? raw)
    {
        var text = raw?.Trim() ?? "";
        var parts = text.Split('|');
        if (parts.Length < 7) return TooFewFields;
        var number = parts[0].Trim();
        if (number.Length != 12 || !number.All(char.IsAsciiDigit)) return NumberInvalid;
        if (!TryDate(parts[3], out var birth) || !TryDate(parts[6], out var issued)) return DateInvalid;
        var name = parts[2].Trim();
        if (name.Length == 0) return TooFewFields;
        return new CccdData(number, Empty(parts[1]), name, birth, Empty(parts[4]), Empty(parts[5]), issued, text);
    }

    private static string? Empty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Trống → null (hợp lệ); có giá trị phải đúng ddMMyyyy.</summary>
    private static bool TryDate(string value, out DateOnly? date)
    {
        date = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (!DateOnly.TryParseExact(value.Trim(), "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return false;
        date = d;
        return true;
    }
}

/// <summary>Một chỗ khác giữa hồ sơ và thẻ (để Nhân sự đối chiếu).</summary>
public sealed record IdentityDifference(string Field, string? ProfileValue, string? CardValue);

public sealed partial class EmployeeIdentityCheck
{
    public static EmployeeIdentityCheck Create(Guid companyId, Guid employeeId, Guid changeRequestId, EmployeeIdentityCheckSource source, CccdData? data,
        string frontKey, string backKey) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        EmployeeId = Guard.Required(employeeId, "employeeId"),
        EmployeeChangeRequestId = Guard.Required(changeRequestId, "changeRequestId"),
        Source = data is null ? EmployeeIdentityCheckSource.None : source,
        QrRaw = data?.Raw is { } raw ? Guard.Optional(raw, "qr", 2000) : null,
        Number = data?.Number,
        OldNumber = Guard.Optional(data?.OldNumber, "oldNumber", 20),
        Name = Guard.Optional(data?.Name, "name", 200),
        BirthDate = data?.BirthDate,
        Sex = Guard.Optional(data?.Sex, "sex", 20),
        Address = Guard.Optional(data?.Address, "address", 500),
        IssueDate = data?.IssueDate,
        FrontKey = Guard.Required(frontKey, "frontKey", 400),
        BackKey = Guard.Required(backKey, "backKey", 400),
        Status = EmployeeIdentityCheckStatus.Pending,
    };

    private static readonly StateMachine<EmployeeIdentityCheckStatus> Transitions = new StateMachine<EmployeeIdentityCheckStatus>("HR_IDENTITY_CHECK")
        .Allow(EmployeeIdentityCheckStatus.Pending, EmployeeIdentityCheckStatus.Verified, EmployeeIdentityCheckStatus.Cancelled);

    /// <summary>Đề nghị đi kèm được duyệt → đã xác thực.</summary>
    public void Verify(DateTimeOffset at)
    {
        Status = Transitions.Move(Status, EmployeeIdentityCheckStatus.Verified);
        VerifiedAt = at;
    }

    /// <summary>Đề nghị đi kèm bị hủy.</summary>
    public void Cancel() => Status = Transitions.Move(Status, EmployeeIdentityCheckStatus.Cancelled);

    /// <summary>Chỗ khác giữa hồ sơ hiện tại và dữ liệu QR (số CCCD, họ tên không phân biệt hoa thường, ngày sinh).</summary>
    public IReadOnlyList<IdentityDifference> Differences(string? profileNumber, string profileName, DateOnly? profileBirthDate)
    {
        if (Source == EmployeeIdentityCheckSource.None) return [];
        var result = new List<IdentityDifference>();
        if (!string.Equals(profileNumber?.Trim(), Number, StringComparison.Ordinal))
            result.Add(new IdentityDifference(ChangeFields.IdentityNumber, profileNumber, Number));
        if (!string.Equals(profileName.Trim(), Name?.Trim(), StringComparison.CurrentCultureIgnoreCase))
            result.Add(new IdentityDifference(ChangeFields.Name, profileName, Name));
        if (profileBirthDate != BirthDate)
            result.Add(new IdentityDifference(ChangeFields.BirthDate, profileBirthDate?.ToString("yyyy-MM-dd"), BirthDate?.ToString("yyyy-MM-dd")));
        return result;
    }
}

public sealed partial class EmployeeChangeRequest
{
    /// <summary>
    /// Đề nghị kèm xác thực CCCD (2026-12-06): các trường thẻ khác hồ sơ (số CCCD, họ tên, ngày sinh – nhân viên chọn sửa theo thẻ) hoặc KHÔNG đổi trường nào
    /// (chỉ xác thực thẻ). Ảnh thẻ là chứng từ.
    /// </summary>
    public static EmployeeChangeRequest CreateIdentityCheck(Guid companyId, Guid employeeId, IReadOnlyList<ChangeItem> items, string reason)
    {
        Guard.Against(items.Any(i => !ChangeFields.All.Contains(i.Field)), ChangeRequestErrors.FieldNotAllowed);
        return new EmployeeChangeRequest
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            Status = EmployeeChangeRequestStatus.Draft,
            Changes = System.Text.Json.JsonSerializer.Serialize(items, Json),
            Reason = Guard.Required(reason, "reason", 1000),
        };
    }
}

public static class IdentityCheckErrors
{
    public static readonly Error PhotosRequired = Error.Validation("IDENTITY_PHOTOS_REQUIRED", "Cần ảnh cả mặt trước và mặt sau CCCD (ảnh JPEG/PNG ≤ 6 MB).", null);
    public static readonly Error NotFound = Error.NotFound("IDENTITY_CHECK_NOT_FOUND", "Đề nghị này không kèm xác thực CCCD.");
}
