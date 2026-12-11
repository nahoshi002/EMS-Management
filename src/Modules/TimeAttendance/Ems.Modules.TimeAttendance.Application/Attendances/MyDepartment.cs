using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;

namespace Ems.Modules.TimeAttendance.Application.Attendances;

/// <summary>Đơn vị công tác chính hôm nay của người đang đăng nhập – null nếu tài khoản không gắn nhân viên hoặc chưa có phân công chính.</summary>
public sealed record MyDepartmentDto(Guid? DepartmentId);

/// <summary>
/// Bảng công mặc định lọc "khoa của tôi" (2026-12-11): trả đơn vị chính để màn hình đặt sẵn bộ lọc (người dùng đổi được). Chỉ là gợi ý hiển thị –
/// phạm vi xem công vẫn kiểm theo quyền TIME.Attendance.Read ở truy vấn bảng công.
/// </summary>
[RequirePermission(TimePermissions.AttendanceRead)]
public sealed record GetMyDepartmentQuery : IQuery<MyDepartmentDto>;

internal sealed class MyDepartmentHandler(ICurrentUser currentUser, ISecurityModuleApi security, IHumanResourceModuleApi humanResource, TimeProvider time)
    : IQueryHandler<GetMyDepartmentQuery, MyDepartmentDto>
{
    public async Task<Result<MyDepartmentDto>> Handle(GetMyDepartmentQuery query, CancellationToken cancellationToken)
    {
        if (await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is not { } employeeId) return new MyDepartmentDto(null);
        var placement = await humanResource.GetPrimaryPlacementAsync(employeeId, EmsTime.ToLocalDate(time.GetUtcNow()), cancellationToken);
        return new MyDepartmentDto(placement?.DepartmentId);
    }
}
