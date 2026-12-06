using Ems.BuildingBlocks.Application.Validation;
using FluentValidation;
using Ems.Modules.TimeAttendance.Application.Rosters;
using Ems.Modules.TimeAttendance.Application.Shifts;

namespace Ems.Modules.TimeAttendance.Application;

// Chốt bảo mật 2026-12-06 (rà soát kiểm tra đầu vào): giới hạn kích thước dữ liệu gửi lên – một lệnh không được giữ transaction / bộ nhớ vô hạn.
// Mức giới hạn đặt rộng hơn nhu cầu nghiệp vụ thực tế của bệnh viện; vượt thì báo lỗi theo trường (400), không ghi gì.

internal sealed class AssignShiftsLimitsValidator : AbstractValidator<AssignShiftsCommand>
{
    public AssignShiftsLimitsValidator()
    {
        RuleFor(x => x.EmployeeIds).MaxItems(500);
        RuleFor(x => x).Must(x => (x.EmployeeIds?.Count ?? 0) * (long)(x.ToDate.DayNumber - x.FromDate.DayNumber + 1) <= 50_000).WithName("EmployeeIds")
            .WithMessage(_ => Texts.T("Một lần phân ca tối đa 50.000 lượt (số nhân viên × số ngày) – chia nhỏ theo đơn vị hoặc khoảng ngày."));
    }
}

internal sealed class ApplyRotationLimitsValidator : AbstractValidator<ApplyRotationPatternCommand>
{
    public ApplyRotationLimitsValidator()
    {
        RuleFor(x => x.EmployeeIds).MaxItems(500);
    }
}

internal sealed class SetRosterCellsLimitsValidator : AbstractValidator<SetRosterCellsCommand>
{
    public SetRosterCellsLimitsValidator()
    {
        RuleFor(x => x.Cells).MaxItems(5_000);
    }
}
