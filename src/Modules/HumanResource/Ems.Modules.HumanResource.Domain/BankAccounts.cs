using Ems.SharedKernel.Banking;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.HumanResource.Domain;

// Tài khoản nhận lương (kế hoạch bước 7 – chủ dự án chốt 2026-12-06): nhân viên khai qua đề nghị sửa thông tin (FR-HR-008), kèm chứng từ; Nhân sự duyệt → tài khoản
// mới Active, tài khoản Active cũ → Inactive (không xóa – B3). Tên chủ TK khác họ tên (bỏ dấu) → cảnh báo, không chặn (B1). Số TK là dữ liệu hạn chế (B8).

/// <summary>Kết quả tra tên qua ngân hàng đổi sang trạng thái lưu trên tài khoản.</summary>
public sealed record BankNameCheck(EmployeeBankAccountNameCheck Result, string? BankHolderName);

public sealed partial class EmployeeBankAccount
{
    public static EmployeeBankAccount Create(Guid companyId, Guid employeeId, Guid changeRequestId, string bankCode, string number, string holderName,
        string employeeName, BankNameCheck check)
    {
        var bank = BankCatalog.Find(bankCode);
        Guard.Against(bank is null, BankAccountErrors.BankNotInCatalog);
        var digits = number?.Trim() ?? "";
        Guard.Against(digits.Length is < 6 or > 19 || !digits.All(char.IsAsciiDigit), BankAccountErrors.NumberInvalid);
        var holder = BankText.Normalize(holderName);
        Guard.Against(holder.Length == 0, BankAccountErrors.HolderRequired);
        return new EmployeeBankAccount
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmployeeId = Guard.Required(employeeId, "employeeId"),
            EmployeeChangeRequestId = Guard.Required(changeRequestId, "changeRequestId"),
            BankCode = bank!.Code,
            Number = digits,
            HolderName = Guard.Required(holder, "holderName", 200),
            NameMatches = holder == BankText.Normalize(employeeName),
            NameCheck = check.Result,
            BankHolderName = Guard.Optional(check.BankHolderName, "bankHolderName", 200),
            Status = EmployeeBankAccountStatus.Pending,
        };
    }

    private static readonly StateMachine<EmployeeBankAccountStatus> Transitions = new StateMachine<EmployeeBankAccountStatus>("HR_BANK_ACCOUNT")
        .Allow(EmployeeBankAccountStatus.Pending, EmployeeBankAccountStatus.Active, EmployeeBankAccountStatus.Cancelled)
        .Allow(EmployeeBankAccountStatus.Active, EmployeeBankAccountStatus.Inactive);

    /// <summary>Đề nghị được duyệt.</summary>
    public void Activate(DateTimeOffset at)
    {
        Status = Transitions.Move(Status, EmployeeBankAccountStatus.Active);
        ActivatedAt = at;
    }

    /// <summary>Có tài khoản mới được duyệt – bản cũ ngừng dùng, giữ lịch sử.</summary>
    public void Deactivate(DateTimeOffset at)
    {
        Status = Transitions.Move(Status, EmployeeBankAccountStatus.Inactive);
        DeactivatedAt = at;
    }

    /// <summary>Đề nghị đi kèm bị hủy.</summary>
    public void Cancel() => Status = Transitions.Move(Status, EmployeeBankAccountStatus.Cancelled);

    /// <summary>Hiện trong đề nghị: "Vietcombank ••••5678 – NGUYEN VAN A" (không lộ đủ số TK trong nội dung đề nghị/nhật ký).</summary>
    public string Display => DisplayOf(BankCode, Number, HolderName);

    public static string DisplayOf(string bankCode, string number, string holderName) =>
        $"{BankCatalog.Find(bankCode)?.ShortName ?? bankCode} {BankText.Mask(number?.Trim())} – {BankText.Normalize(holderName)}";
}

public sealed partial class EmployeeChangeRequest
{
    /// <summary>Đề nghị đổi tài khoản nhận lương: một mục "BankAccount" (giá trị đã che), luôn cần chứng từ (ảnh thẻ/sao kê có tên chủ TK).</summary>
    public static EmployeeChangeRequest CreateBankAccount(Guid companyId, Guid employeeId, string? currentDisplay, string newDisplay, string reason) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        EmployeeId = Guard.Required(employeeId, "employeeId"),
        Status = EmployeeChangeRequestStatus.Draft,
        Changes = System.Text.Json.JsonSerializer.Serialize(new[] { new ChangeItem(ChangeFields.BankAccount, currentDisplay, newDisplay) }, Json),
        Reason = Guard.Required(reason, "reason", 1000),
    };
}

public static class BankAccountErrors
{
    public static readonly Error BankNotInCatalog = Error.Validation("bankCode", "Ngân hàng không có trong danh mục (Agribank, VietinBank, BIDV, Vietcombank).");
    public static readonly Error NumberInvalid = Error.Validation("accountNumber", "Số tài khoản chỉ gồm chữ số, dài 6–19 số.");
    public static readonly Error HolderRequired = Error.Validation("holderName", "Nhập tên chủ tài khoản.");
    public static readonly Error NotFound = Error.NotFound("HR_BANK_ACCOUNT_NOT_FOUND", "Đề nghị này không kèm tài khoản nhận lương.");
}
