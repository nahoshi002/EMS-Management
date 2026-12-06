using System.Globalization;
using System.Text.Json;
using Ems.SharedKernel.Banking;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Payroll.Domain;

// Chi lương qua ngân hàng (kế hoạch bước 7 – chủ dự án chốt 2026-12-06):
// - tệp chi lương theo mẫu cấu hình được của từng ngân hàng (B4–B10) – mẫu khởi tạo KHÔNG phải mẫu chính thức, phải đối chiếu cổng ngân hàng trước khi dùng thật;
// - lệnh chi qua API (G1–G12): EMS đẩy lệnh sang ngân hàng ở trạng thái chờ người có thẩm quyền duyệt OTP/token trên cổng ngân hàng; mất phản hồi → Unknown,
//   chờ đối soát, không tự gửi lại. Kỳ lương, lô chi không bị sửa (quy tắc 6) – kết quả ghi vào lệnh; đối soát lô là thao tác riêng của người dùng.

/// <summary>Trường dữ liệu có thể đặt vào một cột của tệp chi lương.</summary>
public static class BankFileFields
{
    public const string Sequence = "Sequence";
    public const string AccountNumber = "AccountNumber";
    public const string HolderName = "HolderName";
    public const string Amount = "Amount";
    public const string Content = "Content";
    public const string BankCode = "BankCode";
    public const string BankName = "BankName";
    public const string Bin = "Bin";
    public const string EmployeeCode = "EmployeeCode";
    public const string EmployeeName = "EmployeeName";

    public static readonly IReadOnlyList<string> All = [Sequence, AccountNumber, HolderName, Amount, Content, BankCode, BankName, Bin, EmployeeCode, EmployeeName];
}

/// <summary>Một cột của tệp: tiêu đề in ở dòng 1 và trường dữ liệu.</summary>
public sealed record BankFileColumn(string Header, string Field);

/// <summary>Một dòng chi (đã chốt tài khoản tại thời điểm xuất/lập lệnh).</summary>
public sealed record PaymentRow(Guid EmployeeId, string EmployeeCode, string EmployeeName, string BankCode, string AccountNumber, string HolderName, decimal Amount);

public sealed partial class BankFileTemplate
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static BankFileTemplate Create(Guid companyId, string bankCode, string name, BankFileTemplateFormat format, IReadOnlyList<BankFileColumn> columns,
        string contentTemplate, int? maxRows, bool isActive, string? note)
    {
        var template = new BankFileTemplate { CompanyId = Guard.Required(companyId, "companyId") };
        template.Set(bankCode, name, format, columns, contentTemplate, maxRows, isActive, note);
        return template;
    }

    public void Set(string bankCode, string name, BankFileTemplateFormat format, IReadOnlyList<BankFileColumn> columns, string contentTemplate, int? maxRows,
        bool isActive, string? note)
    {
        Guard.Against(BankCatalog.Find(bankCode) is null, BankFileErrors.BankNotInCatalog);
        Guard.Against(columns.Count == 0 || columns.Any(c => string.IsNullOrWhiteSpace(c.Header) || !BankFileFields.All.Contains(c.Field)),
            BankFileErrors.ColumnsInvalid);
        Guard.Against(!columns.Any(c => c.Field == BankFileFields.AccountNumber) || !columns.Any(c => c.Field == BankFileFields.Amount),
            BankFileErrors.ColumnsInvalid);
        Guard.Against(maxRows is <= 0, BankFileErrors.MaxRowsInvalid);
        BankCode = BankCatalog.Find(bankCode)!.Code;
        Name = Guard.Required(name, "name", 200);
        Format = format;
        Columns = Guard.Required(JsonSerializer.Serialize(columns.Select(c => c with { Header = c.Header.Trim() }), Json), "columns", 4000);
        ContentTemplate = Guard.Required(contentTemplate, "contentTemplate", 200);
        MaxRows = maxRows;
        IsActive = isActive;
        Note = Guard.Optional(note, "note", 1000);
    }

    public IReadOnlyList<BankFileColumn> GetColumns() => JsonSerializer.Deserialize<List<BankFileColumn>>(Columns, Json) ?? [];

    /// <summary>Nội dung chuyển khoản: {MM}, {yyyy}, {EmployeeCode}, {EmployeeName}, {BatchNumber}; bỏ dấu, in hoa (ngân hàng thường không nhận dấu), tối đa 200.</summary>
    public static string RenderContent(string template, int year, int month, string batchNumber, string employeeCode, string employeeName)
    {
        var text = template.Replace("{MM}", month.ToString("00", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{yyyy}", year.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{EmployeeCode}", employeeCode, StringComparison.Ordinal)
            .Replace("{EmployeeName}", employeeName, StringComparison.Ordinal)
            .Replace("{BatchNumber}", batchNumber, StringComparison.Ordinal);
        var normalized = BankText.Normalize(text);
        return normalized.Length > 200 ? normalized[..200] : normalized;
    }

    /// <summary>Giá trị một ô theo trường (tiền: số nguyên đồng, không phân cách).</summary>
    public static string Cell(string field, int sequence, PaymentRow row, string content) => field switch
    {
        BankFileFields.Sequence => sequence.ToString(CultureInfo.InvariantCulture),
        BankFileFields.AccountNumber => row.AccountNumber,
        BankFileFields.HolderName => row.HolderName,
        BankFileFields.Amount => Math.Round(row.Amount, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture),
        BankFileFields.Content => content,
        BankFileFields.BankCode => row.BankCode,
        BankFileFields.BankName => BankCatalog.Find(row.BankCode)?.ShortName ?? row.BankCode,
        BankFileFields.Bin => BankCatalog.Find(row.BankCode)?.Bin ?? "",
        BankFileFields.EmployeeCode => row.EmployeeCode,
        BankFileFields.EmployeeName => row.EmployeeName,
        _ => "",
    };

    /// <summary>
    /// Mẫu khởi tạo theo các cột phổ biến của tệp chi lương. KHÔNG phải mẫu chính thức của ngân hàng – kế toán phải đối chiếu mẫu tải từ cổng ngân hàng doanh nghiệp
    /// và sửa cột cho khớp trước khi dùng thật (plan bước 7).
    /// </summary>
    public static IReadOnlyList<BankFileTemplate> Defaults(Guid companyId) =>
        BankCatalog.All.Select(b => Create(companyId, b.Code, $"Chi lương {b.ShortName} (mẫu khởi tạo)", BankFileTemplateFormat.Xlsx,
            [
                new("STT", BankFileFields.Sequence), new("Số tài khoản", BankFileFields.AccountNumber), new("Tên người thụ hưởng", BankFileFields.HolderName),
                new("Số tiền", BankFileFields.Amount), new("Nội dung", BankFileFields.Content),
            ],
            "Luong T{MM}/{yyyy} {EmployeeCode}", null, true,
            "Mẫu khởi tạo theo cột phổ biến – CHƯA đối chiếu mẫu chính thức của ngân hàng. Kiểm tra với cổng ngân hàng doanh nghiệp rồi sửa cột trước khi dùng."))
        .ToList();
}

public sealed partial class PaymentBatchFile
{
    public static PaymentBatchFile Create(Guid companyId, Guid batchId, Guid templateId, int part, string name, string storageKey, string sha256, int rowCount,
        decimal total) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        PaymentBatchId = Guard.Required(batchId, "batchId"),
        BankFileTemplateId = Guard.Required(templateId, "templateId"),
        Part = part,
        Name = Guard.Required(name, "name", 200),
        StorageKey = Guard.Required(storageKey, "storageKey", 400),
        Sha256 = Guard.Required(sha256, "sha256", 64),
        RowCount = rowCount,
        TotalAmount = total,
    };
}

/// <summary>Sự kiện Outbox: Worker gửi lệnh sang ngân hàng (ngoài transaction – quy tắc 8).</summary>
public sealed record BankTransferOrderPrepared(Guid OrderId) : DomainEvent
{
    public override string? DeduplicationKey => $"BankTransferOrderPrepared:{OrderId:N}";
}

public sealed partial class BankTransferOrder
{
    private static readonly StateMachine<BankTransferOrderStatus> Transitions = new StateMachine<BankTransferOrderStatus>("PAY_BANK_TRANSFER")
        .Allow(BankTransferOrderStatus.Prepared, BankTransferOrderStatus.Sending)
        .Allow(BankTransferOrderStatus.Sending, BankTransferOrderStatus.Pending_Bank_Approval, BankTransferOrderStatus.Rejected, BankTransferOrderStatus.Unknown,
            BankTransferOrderStatus.Not_Received)
        .Allow(BankTransferOrderStatus.Pending_Bank_Approval, BankTransferOrderStatus.Completed, BankTransferOrderStatus.Rejected)
        .Allow(BankTransferOrderStatus.Unknown, BankTransferOrderStatus.Pending_Bank_Approval, BankTransferOrderStatus.Completed,
            BankTransferOrderStatus.Rejected, BankTransferOrderStatus.Not_Received);

    public static BankTransferOrder Create(Guid companyId, Guid batchId, string bankCode, BankTransferOrderConnector connector, string? provider,
        string clientReference, int lineCount, decimal total)
    {
        var order = new BankTransferOrder
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            PaymentBatchId = Guard.Required(batchId, "batchId"),
            BankCode = Guard.Required(bankCode, "bankCode", 20),
            Connector = connector,
            Provider = Guard.Optional(provider, "provider", 100),
            ClientReference = Guard.Required(clientReference, "clientReference", 50),
            Status = BankTransferOrderStatus.Prepared,
            LineCount = lineCount,
            TotalAmount = total,
        };
        Guard.Against(lineCount == 0, BankFileErrors.NothingToPay);
        return order;
    }

    /// <summary>Gắn sự kiện gửi sau khi có khóa (EF sinh khi Add).</summary>
    public void Queue() => Raise(new BankTransferOrderPrepared(Id));

    /// <summary>Lệnh còn mở: chưa có kết quả cuối – không lập lệnh thứ hai cho cùng lô + ngân hàng (G4).</summary>
    public bool IsOpen => Status is BankTransferOrderStatus.Prepared or BankTransferOrderStatus.Sending or BankTransferOrderStatus.Pending_Bank_Approval
        or BankTransferOrderStatus.Unknown;

    /// <summary>Kết quả cuối (không hỏi lại ngân hàng nữa).</summary>
    public bool IsFinal => Status is BankTransferOrderStatus.Completed or BankTransferOrderStatus.Rejected or BankTransferOrderStatus.Not_Received;

    public void StartSending(DateTimeOffset at)
    {
        Status = Transitions.Move(Status, BankTransferOrderStatus.Sending);
        SentAt = at;
    }

    public void Accepted(string? bankReference, string? message)
    {
        Status = Transitions.Move(Status, BankTransferOrderStatus.Pending_Bank_Approval);
        BankReference = Guard.Optional(bankReference, "bankReference", 100) ?? BankReference;
        Note(message);
    }

    public void Reject(string? message, DateTimeOffset at)
    {
        Status = Transitions.Move(Status, BankTransferOrderStatus.Rejected);
        CompletedAt = at;
        Note(message);
    }

    /// <summary>Mất phản hồi khi gửi – chờ đối soát, không tự gửi lại.</summary>
    public void MarkUnknown(string? message)
    {
        Status = Transitions.Move(Status, BankTransferOrderStatus.Unknown);
        Note(message);
    }

    /// <summary>Chắc chắn ngân hàng không có lệnh (chưa gửi được, hoặc đối soát báo không có) – được lập lệnh mới.</summary>
    public void MarkNotReceived(string? message, DateTimeOffset at)
    {
        Status = Transitions.Move(Status, BankTransferOrderStatus.Not_Received);
        CompletedAt = at;
        Note(message);
    }

    public void Complete(string? bankReference, string? message, DateTimeOffset at)
    {
        Status = Transitions.Move(Status, BankTransferOrderStatus.Completed);
        BankReference = Guard.Optional(bankReference, "bankReference", 100) ?? BankReference;
        CompletedAt = at;
        Note(message);
    }

    public void Checked(DateTimeOffset at, string? message)
    {
        CheckedAt = at;
        if (message is not null) Note(message);
    }

    private void Note(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Message = message.Length > 1000 ? message[..1000] : message;
    }
}

public sealed partial class BankTransferLine
{
    public static BankTransferLine Create(Guid companyId, Guid orderId, PaymentRow row, string content) => new()
    {
        CompanyId = Guard.Required(companyId, "companyId"),
        BankTransferOrderId = Guard.Required(orderId, "orderId"),
        EmployeeId = Guard.Required(row.EmployeeId, "employeeId"),
        AccountNumber = Guard.Required(row.AccountNumber, "accountNumber", 30),
        HolderName = Guard.Required(row.HolderName, "holderName", 200),
        Amount = row.Amount,
        Content = Guard.Required(content, "content", 200),
        Status = BankTransferLineStatus.Pending,
    };

    public void MarkPaid(string? bankReference)
    {
        Status = BankTransferLineStatus.Paid;
        BankReference = Guard.Optional(bankReference, "bankReference", 100);
        FailureReason = null;
    }

    public void MarkFailed(string? reason)
    {
        Status = BankTransferLineStatus.Failed;
        var text = string.IsNullOrWhiteSpace(reason) ? "Ngân hàng báo lỗi" : reason;
        FailureReason = text.Length > 500 ? text[..500] : text;
    }
}

public static class BankFileErrors
{
    public static readonly Error BankNotInCatalog = Error.Validation("bankCode", "Ngân hàng không có trong danh mục (Agribank, VietinBank, BIDV, Vietcombank).");
    public static readonly Error ColumnsInvalid = Error.Validation("columns", "Mẫu cần ít nhất cột Số tài khoản và Số tiền; mỗi cột có tiêu đề và trường hợp lệ.");
    public static readonly Error MaxRowsInvalid = Error.Validation("maxRows", "Số dòng tối đa phải lớn hơn 0.");
    public static readonly Error NothingToPay = Error.BusinessRule("PAY_BANK_NOTHING_TO_PAY", "Không có dòng chi nào hợp lệ cho ngân hàng này.");
    public static readonly Error BatchNotOpen = Error.BusinessRule("PAY_BATCH_NOT_OPEN",
        "Lô chi đã có kết quả hoặc đã hủy – không xuất tệp/gửi lệnh mới.");
    public static readonly Error OrderOpen = Error.Conflict("PAY_BANK_ORDER_OPEN",
        "Lô đã có lệnh chi đang chờ ở ngân hàng này – đối soát xong mới gửi lệnh mới.");
    public static readonly Error SameMaker = Error.Forbidden("PAY_BANK_SAME_MAKER", "Người gửi lệnh chi phải khác người lập lô chi lương.");
    public static readonly Error OrdersPending = Error.BusinessRule("PAY_BANK_ORDERS_PENDING",
        "Còn lệnh chi chưa có kết quả cuối – đối soát với ngân hàng trước khi ghi kết quả lô.");
    public static readonly Error NoCompletedOrder = Error.BusinessRule("PAY_BANK_NO_COMPLETED_ORDER", "Lô chưa có lệnh chi nào được ngân hàng hoàn tất.");
}
