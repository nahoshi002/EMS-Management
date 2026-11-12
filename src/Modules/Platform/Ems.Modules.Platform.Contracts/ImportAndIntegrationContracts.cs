using System.Text.Json;
using Ems.SharedKernel.Contracts;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Contracts;

// ---- Import_Batch (FR-SYS-006) ----

public sealed record ImportColumnDto(string Name, bool Required, string Description);

/// <summary>Loại nhập đang hỗ trợ và cột của mẫu nhập.</summary>
public sealed record ImportTypeDto(string Type, string RequiredPermission, IReadOnlyList<ImportColumnDto> Columns);

public sealed record ImportRowErrorDto(int LineNumber, IReadOnlyList<string> Errors);

/// <summary>
/// Kết quả kiểm tra hoặc ghi một lô. <paramref name="ValidRows"/> là số dòng hợp lệ (khi kiểm tra) hoặc đã ghi (khi xác nhận);
/// <paramref name="Errors"/> tối đa 100 dòng đầu, đủ danh sách trong tệp lỗi (GET /Import_Batch/{id}/Errors).
/// </summary>
public sealed record ImportBatchResultDto(ImportBatchDto Batch, int ValidRows, int ErrorRows, bool HasErrorFile,
    IReadOnlyList<ImportRowErrorDto> Errors) : IVersionedDto
{
    public string RowVersion => Batch.RowVersion;
}

// ---- Integration_Message (BR-INT-01, NFR-INT-001) ----

/// <summary><paramref name="Duplicate"/> = true khi sự kiện đã xử lý trước đó: không tạo giao dịch nội bộ thứ hai.</summary>
public sealed record IntegrationReceiptDto(IntegrationMessageDto Message, bool Duplicate);

public sealed record ReceiveIntegrationMessageRequest(string SystemCode, string ExternalEventId, string MessageType, JsonElement Payload);

/// <summary>Đối soát: <paramref name="AllowRetry"/> = true cho phép nạp/gửi lại; false đóng tin nhắn (Resolved).</summary>
public sealed record ReconcileIntegrationMessageRequest(bool AllowRetry, string Reason);

/// <summary>Kết quả gửi ra ngoài: Unknown = không biết bên kia đã nhận chưa → đối soát, không tự gửi lại (như SQ08).</summary>
public enum OutboundOutcome
{
    Succeeded,
    Failed,
    Unknown,
}

/// <summary><paramref name="AlreadyProcessed"/> = true: đã gửi thành công trước đó, không gửi lại.</summary>
public sealed record OutboundTicket(Guid MessageId, bool AlreadyProcessed);

/// <summary>
/// Sổ gửi tích hợp cho phân hệ nghiệp vụ (vd FIN-007 đồng bộ kế toán khi chốt NV-05). Gọi ngoài transaction nghiệp vụ,
/// trước và sau lời gọi hệ thống ngoài: Begin → gọi ngoài → Complete.
/// </summary>
public interface IIntegrationLedger
{
    Task<Result<OutboundTicket>> BeginOutboundAsync(string systemCode, string externalEventId, string payloadHash,
        CancellationToken cancellationToken = default);

    Task<Result> CompleteOutboundAsync(Guid messageId, OutboundOutcome outcome, string? detail, CancellationToken cancellationToken = default);
}
