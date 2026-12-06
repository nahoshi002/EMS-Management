using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Documents.Application.Documents;

namespace Ems.Modules.Documents.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class RequireReadLimitsValidator : AbstractValidator<RequireReadCommand>
{
    public RequireReadLimitsValidator()
    {
        RuleFor(x => x.Request.EmployeeIds).MaxItems(500);
        RuleFor(x => x.Request.DepartmentIds).MaxItems(200);
    }
}
