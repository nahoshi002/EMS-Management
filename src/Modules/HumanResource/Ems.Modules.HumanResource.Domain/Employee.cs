using Ems.SharedKernel.Domain;

namespace Ems.Modules.HumanResource.Domain;

/// <summary>Hành vi của Employee (FR-HR-001). Thuộc tính sinh trong Generated/Employee.g.cs.</summary>
public sealed partial class Employee
{
    private static readonly StateMachine<EmployeeStatus> Transitions = new StateMachine<EmployeeStatus>("HR_EMPLOYEE")
        .Allow(EmployeeStatus.Active, EmployeeStatus.Inactive)
        .Allow(EmployeeStatus.Inactive, EmployeeStatus.Active);

    /// <summary>Hồ sơ mới ở trạng thái nháp; phát hành sau khi được duyệt (FR-HR-001, API-HR-05, AC01).</summary>
    public static Employee Create(Guid companyId, string code, string name, DateOnly? birthDate, string? email, string? phone,
        string? identityNumber, DateOnly? hireDate) =>
        New(companyId, code, name, birthDate, email, phone, identityNumber, hireDate, EmployeeStatus.Draft);

    /// <summary>
    /// Chuyển đổi dữ liệu khi đưa hệ thống vào dùng (nhập lô FR-SYS-006): hồ sơ đã có hiệu lực ở hệ thống cũ nên vào thẳng Active
    /// (đã chốt 2026-11-11). Quyền tạo và kiểm tra từng dòng vẫn áp dụng.
    /// </summary>
    public static Employee CreateMigrated(Guid companyId, string code, string name, DateOnly? birthDate, string? email, string? phone,
        string? identityNumber, DateOnly? hireDate) =>
        New(companyId, code, name, birthDate, email, phone, identityNumber, hireDate, EmployeeStatus.Active);

    private static Employee New(Guid companyId, string code, string name, DateOnly? birthDate, string? email, string? phone,
        string? identityNumber, DateOnly? hireDate, EmployeeStatus status)
    {
        var employee = new Employee { CompanyId = Guard.Required(companyId, "companyId"), Status = status };
        employee.UpdateProfile(code, name, birthDate, email, phone, hireDate);
        employee.SetIdentityNumber(identityNumber);
        return employee;
    }

    public bool IsDraft => Status == EmployeeStatus.Draft;

    /// <summary>FR-HR-001 "hồ sơ thiếu trường bắt buộc không được phát hành": quy trình Approved → Active.</summary>
    public void Publish()
    {
        Guard.Against(!IsDraft, HumanResourceErrors.EmployeeNotDraft);
        Status = EmployeeStatus.Active;
    }

    public void UpdateProfile(string code, string name, DateOnly? birthDate, string? email, string? phone, DateOnly? hireDate)
    {
        Code = Guard.Required(code, "code", 30);
        Name = Guard.Required(name, "name", 200);
        BirthDate = birthDate;
        Email = Guard.Optional(email, "email", 320);
        Phone = PhoneNumbers.Assign(Phone, phone); // chuẩn hóa số mới/sửa (2026-12-10); số cũ không đổi thì giữ nguyên
        HireDate = hireDate;
    }

    /// <summary>Số định danh là trường hạn chế (FR-IAM-005); tầng ứng dụng kiểm tra quyền trước khi gọi.</summary>
    public void SetIdentityNumber(string? identityNumber) => IdentityNumber = Guard.Optional(identityNumber, "identityNumber", 50);

    /// <summary>Giá trị hiện tại của trường tự phục vụ (FR-HR-008) dạng chuỗi; ngày theo yyyy-MM-dd.</summary>
    public string? CurrentValue(string field) => field switch
    {
        ChangeFields.Name => Name,
        ChangeFields.BirthDate => BirthDate?.ToString("yyyy-MM-dd"),
        ChangeFields.Email => Email,
        ChangeFields.Phone => Phone,
        ChangeFields.IdentityNumber => IdentityNumber,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };

    /// <summary>Áp một trường của đề nghị đã duyệt (FR-HR-008); kiểm tra như sửa hồ sơ thông thường.</summary>
    public void ApplyChange(string field, string? value)
    {
        switch (field)
        {
            case ChangeFields.Name: Name = Guard.Required(value, "name", 200); break;
            case ChangeFields.BirthDate: BirthDate = string.IsNullOrWhiteSpace(value) ? null : DateOnly.Parse(value); break;
            case ChangeFields.Email: Email = Guard.Optional(value, "email", 320); break;
            case ChangeFields.Phone: Phone = PhoneNumbers.Assign(Phone, value); break;
            case ChangeFields.IdentityNumber: SetIdentityNumber(value); break;
            default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
        }
    }

    /// <summary>Ngừng/kích hoạt hồ sơ đã phát hành. Hồ sơ nháp chỉ thành Active qua duyệt (<see cref="Publish"/>).</summary>
    public void ChangeStatus(EmployeeStatus status)
    {
        Guard.Against(IsDraft || status == EmployeeStatus.Draft, HumanResourceErrors.EmployeeRequiresApproval);
        Status = Transitions.Move(Status, status);
    }
}
