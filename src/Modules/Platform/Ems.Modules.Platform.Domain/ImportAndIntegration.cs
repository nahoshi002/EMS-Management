using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// Lô nhập (FR-SYS-006): Validated (đã kiểm tra, chưa ghi) → Importing (đang ghi) → Completed; hoặc Validated → Cancelled.
/// Importing → Importing cho phép chạy lại lô bị gián đoạn: bộ nhập bỏ qua dòng đã tồn tại nên không sinh bản ghi trùng.
/// </summary>
public sealed partial class ImportBatch
{
    private static readonly StateMachine<ImportBatchStatus> Transitions = new StateMachine<ImportBatchStatus>("IMPORT_BATCH")
        .Allow(ImportBatchStatus.Validated, ImportBatchStatus.Importing, ImportBatchStatus.Cancelled)
        .Allow(ImportBatchStatus.Importing, ImportBatchStatus.Importing, ImportBatchStatus.Completed);

    public static ImportBatch CreateValidated(Guid companyId, string type, string sourceHash, int rowsTotal, string? errorFileKey)
    {
        Guard.Against(sourceHash.Length != 64, Error.Validation("sourceHash", "Mã băm nguồn phải có 64 ký tự."));
        return new ImportBatch
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Type = Guard.Required(type, "type", 100),
            SourceHash = sourceHash.ToLowerInvariant(),
            RowsTotal = Guard.NonNegative(rowsTotal, "rowsTotal"),
            RowsAccepted = 0,
            ErrorFileKey = Guard.Optional(errorFileKey, "errorFileKey", 500),
            Status = ImportBatchStatus.Validated,
        };
    }

    public void StartImport() => Status = Transitions.Move(Status, ImportBatchStatus.Importing);

    public void Complete(int rowsAccepted, string? errorFileKey)
    {
        Guard.Against(rowsAccepted < 0 || rowsAccepted > RowsTotal, Error.Validation("rowsAccepted", "Số dòng nhập không hợp lệ."));
        Status = Transitions.Move(Status, ImportBatchStatus.Completed);
        RowsAccepted = rowsAccepted;
        ErrorFileKey = Guard.Optional(errorFileKey, "errorFileKey", 500);
    }

    public void Cancel() => Status = Transitions.Move(Status, ImportBatchStatus.Cancelled);
}

/// <summary>
/// Sổ trao đổi tích hợp (BR-INT-01, NFR-INT-001): mỗi (hệ thống, mã sự kiện) một dòng duy nhất.
/// <code>
/// Processing → Processed
///     └→ Needs_Reconciliation ─AllowRetry→ Retry_Allowed ─Retry→ Processing (Retry_Count + 1)
///                             └─Resolve→ Resolved
/// </code>
/// Lỗi hoặc kết quả chưa rõ luôn qua đối soát trước khi nạp lại; đã Processed thì nhận lại không tạo giao dịch thứ hai.
/// </summary>
public sealed partial class IntegrationMessage
{
    private static readonly StateMachine<IntegrationMessageStatus> Transitions = new StateMachine<IntegrationMessageStatus>("INTEGRATION_MESSAGE")
        .Allow(IntegrationMessageStatus.Processing, IntegrationMessageStatus.Processed, IntegrationMessageStatus.Needs_Reconciliation)
        .Allow(IntegrationMessageStatus.Needs_Reconciliation, IntegrationMessageStatus.Retry_Allowed, IntegrationMessageStatus.Resolved)
        .Allow(IntegrationMessageStatus.Retry_Allowed, IntegrationMessageStatus.Processing, IntegrationMessageStatus.Needs_Reconciliation);

    public static IntegrationMessage Start(Guid companyId, string systemCode, string externalEventId, IntegrationMessageDirection direction,
        string payloadHash)
    {
        Guard.Against(payloadHash.Length != 64, Error.Validation("payloadHash", "Mã băm nội dung phải có 64 ký tự."));
        return new IntegrationMessage
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            SystemCode = Guard.Required(systemCode, "systemCode", 100),
            ExternalEventId = Guard.Required(externalEventId, "externalEventId", 200),
            Direction = direction,
            PayloadHash = payloadHash.ToLowerInvariant(),
            Status = IntegrationMessageStatus.Processing,
            RetryCount = 0,
        };
    }

    /// <summary>
    /// TẠM THỜI (thông số vận hành, chờ NV-05): dòng Processing không đổi sau thời gian này coi là kết quả chưa rõ (tiến trình dừng giữa chừng),
    /// người vận hành được đưa vào đối soát.
    /// </summary>
    public static readonly TimeSpan ProcessingStaleAfter = TimeSpan.FromMinutes(15);

    public bool IsStaleProcessing(DateTimeOffset now) =>
        Status == IntegrationMessageStatus.Processing && now - (UpdatedAt ?? CreatedAt) >= ProcessingStaleAfter;

    public void MarkProcessed() => Status = Transitions.Move(Status, IntegrationMessageStatus.Processed);

    /// <summary>Lỗi xử lý, kết quả gửi chưa rõ, hoặc nhận lại cùng mã với nội dung khác.</summary>
    public void MarkForReconciliation()
    {
        if (Status != IntegrationMessageStatus.Needs_Reconciliation) Status = Transitions.Move(Status, IntegrationMessageStatus.Needs_Reconciliation);
    }

    /// <summary>Đối soát xong, cho phép nguồn gửi lại (nhận) hoặc hệ thống gửi lại (gửi).</summary>
    public void AllowRetry() => Status = Transitions.Move(Status, IntegrationMessageStatus.Retry_Allowed);

    /// <summary>Đối soát xong, đóng – không xử lý lại (vd đã xác nhận giao dịch tồn tại ở phía bên kia).</summary>
    public void Resolve() => Status = Transitions.Move(Status, IntegrationMessageStatus.Resolved);

    /// <summary>Nạp lại sau đối soát: nội dung phải đúng bản đã ghi sổ.</summary>
    public void Retry(string payloadHash)
    {
        Guard.Against(!string.Equals(payloadHash, PayloadHash, StringComparison.OrdinalIgnoreCase), PlatformErrors.IntegrationPayloadConflict);
        Status = Transitions.Move(Status, IntegrationMessageStatus.Processing);
        RetryCount++;
    }
}
