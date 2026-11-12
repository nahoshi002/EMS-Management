using System.Globalization;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Domain;
using Ems.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Employees;

/// <summary>
/// Nhập lô hồ sơ nhân viên (FR-SYS-006; chuyển đổi dữ liệu khi đưa hệ thống vào dùng). Tên cột = tên cột sổ 06.
/// Mỗi dòng áp đúng quy tắc tạo nhân viên: kiểm tra như API-HR-02 (CreateEmployeeValidator), mã duy nhất trong công ty (FR-HR-001),
/// số định danh cần quyền HR.Employee.Identity (FR-IAM-005). Mã đã tồn tại → lỗi "trùng", không tạo bản ghi thứ hai.
/// </summary>
internal sealed class EmployeeImportHandler(IHumanResourceDbContext db, IPermissionService permissions, ICurrentUser currentUser) : IImportHandler
{
    private const string Code = "Employee_Code";
    private const string Name = "Employee_Name";
    private const string BirthDate = "Employee_Birth_Date";
    private const string Email = "Employee_Email";
    private const string Phone = "Employee_Phone";
    private const string Identity = "Employee_Identity_Number";
    private const string HireDate = "Employee_Hire_Date";

    public string ImportType => nameof(Employee);

    public string RequiredPermission => HumanResourcePermissions.Employee.Create;

    public IReadOnlyList<ImportColumn> Columns { get; } =
    [
        new(Code, true, "Mã nhân viên, tối đa 30 ký tự, duy nhất trong công ty"),
        new(Name, true, "Họ tên, tối đa 200 ký tự"),
        new(BirthDate, false, "Ngày sinh yyyy-MM-dd"),
        new(Email, false, "Thư điện tử"),
        new(Phone, false, "Số điện thoại, tối đa 30 ký tự"),
        new(Identity, false, "Số định danh – chỉ người có quyền HR.Employee.Identity được nhập (FR-IAM-005)"),
        new(HireDate, false, "Ngày vào làm yyyy-MM-dd"),
    ];

    public async Task<IReadOnlyList<ImportRowResult>> ValidateAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default) =>
        (await CheckAsync(rows, cancellationToken)).Select(c => c.Result).ToList();

    public async Task<IReadOnlyList<ImportRowResult>> ImportAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default)
    {
        var checkedRows = await CheckAsync(rows, cancellationToken);
        foreach (var row in checkedRows.Where(r => r.Result.IsValid))
            db.Employees.Add(row.Employee!);
        // Một transaction cho cả lô: cùng Audit_Log/Outbox như tạo từng hồ sơ.
        await db.SaveChangesAsync(cancellationToken);
        return checkedRows.Select(c => c.Result).ToList();
    }

    private async Task<List<(ImportRowResult Result, Employee? Employee)>> CheckAsync(IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken)
    {
        var canSetIdentity = await permissions.HasPermissionAsync(HumanResourcePermissions.Employee.Identity, cancellationToken);
        var codes = rows.Select(r => r[Code]).Where(c => c is not null).Select(c => c!).Distinct().ToList();
        var existing = (await db.Employees.Where(e => codes.Contains(e.Code)).Select(e => e.Code).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validator = new CreateEmployeeValidator();
        var output = new List<(ImportRowResult, Employee?)>();

        foreach (var row in rows)
        {
            var errors = new List<string>();
            var birth = ParseDate(row[BirthDate], BirthDate, errors);
            var hire = ParseDate(row[HireDate], HireDate, errors);
            var command = new CreateEmployeeCommand(row[Code] ?? string.Empty, row[Name] ?? string.Empty, birth, row[Email], row[Phone],
                row[Identity], hire);

            errors.AddRange((await validator.ValidateAsync(command, cancellationToken)).Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"));
            if (command.IdentityNumber is not null && !canSetIdentity)
                errors.Add($"{Identity}: không có quyền nhập số định danh (FR-IAM-005).");

            var code = command.Code.Trim();
            if (code.Length > 0)
            {
                if (existing.Contains(code)) errors.Add($"{Code}: mã '{code}' đã tồn tại trong công ty (FR-HR-001) – không tạo trùng.");
                else if (!seen.Add(code)) errors.Add($"{Code}: mã '{code}' lặp trong tệp.");
            }

            Employee? employee = null;
            if (errors.Count == 0)
            {
                try
                {
                    employee = Employee.CreateMigrated(currentUser.CompanyId, code, command.Name, birth, command.Email, command.Phone,
                        command.IdentityNumber, hire);
                }
                catch (DomainException ex)
                {
                    errors.Add(ex.Error.Message);
                }
            }
            output.Add((new ImportRowResult(row.LineNumber, errors), employee));
        }
        return output;
    }

    private static DateOnly? ParseDate(string? value, string column, List<string> errors)
    {
        if (value is null) return null;
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        errors.Add($"{column}: '{value}' không đúng định dạng yyyy-MM-dd.");
        return null;
    }
}
