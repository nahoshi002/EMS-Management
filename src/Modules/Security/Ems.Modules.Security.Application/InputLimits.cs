using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.Security.Application.Roles;

namespace Ems.Modules.Security.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class SetRolePermissionsLimitsValidator : AbstractValidator<SetRolePermissionsCommand>
{
    public SetRolePermissionsLimitsValidator()
    {
        RuleFor(x => x.Permissions).MaxItems(1_000);
    }
}
