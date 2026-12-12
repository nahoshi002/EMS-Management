using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.HumanResource.Infrastructure;

/// <summary>
/// Worker – C2 (chốt 2026-12-12, SQ01 "Lưu người nhận và việc được giao"): báo người phụ trách việc tiếp nhận mới bằng thông báo nội bộ.
/// Idempotent: khóa chống trùng theo việc + người nhận (giao lại sự kiện không tạo thông báo thứ hai).
/// </summary>
internal sealed class EmployeeHiringTaskAssignedHandler(IHumanResourceDbContext db, INotificationPublisher notifications,
    ILogger<EmployeeHiringTaskAssignedHandler> logger) : IOutboxMessageHandler
{
    public string EventType => nameof(EmployeeHiringTaskAssigned);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<EmployeeHiringTaskAssigned>();
        if (data is null)
        {
            logger.LogError("Không đọc được EmployeeHiringTaskAssigned trong Outbox {OutboxId}.", message.Id);
            return OutboxHandleResult.Failed;
        }
        var employee = await db.Employees.AsNoTracking().Where(e => e.Id == data.EmployeeId).Select(e => e.Code + " – " + e.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? "";
        await notifications.PublishAsync(NotificationRequest.Localized(data.UserIds, nameof(EmployeeHiringTask), message.SourceId,
            () => Texts.F("Việc tiếp nhận nhân viên mới {0}: {1}", employee, TypeLabel(data.TaskType)),
            $"{nameof(EmployeeHiringTask)}:{message.SourceId:N}"), cancellationToken);
        return OutboxHandleResult.Done;
    }

    private static string TypeLabel(string type) => type switch
    {
        nameof(EmployeeHiringTaskType.Account_Provisioning) => Texts.T("Cấp tài khoản"),
        nameof(EmployeeHiringTaskType.Equipment_Handover) => Texts.T("Bàn giao thiết bị"),
        nameof(EmployeeHiringTaskType.Induction_Training) => Texts.T("Đào tạo hội nhập"),
        _ => type,
    };
}

/// <summary>
/// Worker – C3 (chốt 2026-12-12, SQ02 "Thu hồi truy cập theo quyết định → Khóa tài khoản và dấu thu hồi phiên"): hồ sơ nghỉ việc đã đóng → khóa mọi tài khoản
/// đang hoạt động của nhân viên (IAM). Idempotent: tài khoản đã khóa thì không làm gì thêm.
/// </summary>
internal sealed class OffboardingClosedHandler(ISecurityModuleApi security, ILogger<OffboardingClosedHandler> logger) : IOutboxMessageHandler
{
    public string EventType => nameof(OffboardingClosed);

    public async Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken)
    {
        var data = message.ReadData<OffboardingClosed>();
        if (data is null)
        {
            logger.LogError("Không đọc được OffboardingClosed trong Outbox {OutboxId}.", message.Id);
            return OutboxHandleResult.Failed;
        }
        var locked = await security.LockEmployeeAccountsAsync(data.EmployeeId,
            LocalizedText.Encode("Đóng hồ sơ nghỉ việc theo quyết định {0}", data.DecisionNumber), cancellationToken);
        logger.LogInformation("Đóng hồ sơ nghỉ việc nhân viên {EmployeeId}: khóa {Count} tài khoản.", data.EmployeeId, locked);
        return OutboxHandleResult.Done;
    }
}
