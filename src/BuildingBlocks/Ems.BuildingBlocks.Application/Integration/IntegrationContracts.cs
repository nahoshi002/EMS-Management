using System.Text.Json;
using Ems.SharedKernel.Results;

namespace Ems.BuildingBlocks.Application.Integration;

/// <summary>
/// Bộ xử lý sự kiện nhận từ một hệ thống ngoài (Integration_Message_System_Code). Phân hệ nghiệp vụ cài đặt khi chốt NV-05
/// (vd TIME – máy chấm công, FIN – kế toán). SYS bảo đảm mỗi (hệ thống, mã sự kiện) chỉ được xử lý một lần (BR-INT-01).
/// Hệ thống chưa có bộ xử lý thì mọi sự kiện bị từ chối.
/// </summary>
public interface IIntegrationInboundHandler
{
    string SystemCode { get; }

    /// <summary>
    /// Ghi giao dịch nội bộ trong transaction của phân hệ. Lỗi trả về → tin nhắn chuyển sang đối soát, không tự thử lại.
    /// Nên dùng <paramref name="externalEventId"/> làm khóa chống trùng ở phía phân hệ (phòng hờ).
    /// </summary>
    Task<Result> HandleAsync(string externalEventId, string messageType, JsonElement payload, CancellationToken cancellationToken = default);
}
