using Ems.BuildingBlocks.Application.Banking;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.SharedKernel.Banking;
using Ems.SharedKernel.Localization;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Payroll.Application.Periods;

// Chi lương qua ngân hàng (kế hoạch bước 7 – chủ dự án chốt 2026-12-06). Tệp chi lương: B4–B7, B9, B10. Lệnh chi qua API: G1–G8, G10, G12.
// Mọi thao tác cần quyền phạm vi toàn công ty (danh sách thực lĩnh của mọi người – như lô chi trả, chốt 2026-11-12).

public sealed record BankFileTemplateViewDto(Guid Id, string BankCode, string BankName, string Name, string Format, IReadOnlyList<BankFileColumn> Columns,
    string ContentTemplate, int? MaxRows, bool IsActive, string? Note, string RowVersion) : Ems.SharedKernel.Contracts.IVersionedDto;

public sealed record ExportBankFileRequest(Guid TemplateId);

public sealed record SendBankTransferRequest(string BankCode);

public sealed record SaveBankFileTemplateRequest(string BankCode, string Name, BankFileTemplateFormat Format, IReadOnlyList<BankFileColumn> Columns,
    string ContentTemplate, int? MaxRows, bool IsActive, string? Note);

/// <summary>Nhân viên không đưa vào tệp/lệnh và lý do (thiếu tài khoản, khác ngân hàng, đã chi ở lệnh trước).</summary>
public sealed record PaymentExclusionDto(Guid EmployeeId, string EmployeeCode, string EmployeeName, decimal Amount, string Reason);

public sealed record PaymentBatchFileViewDto(Guid Id, Guid PaymentBatchId, Guid TemplateId, int Part, string Name, string Sha256, int RowCount, decimal TotalAmount,
    DateTimeOffset CreatedAt);

/// <param name="BatchTotal">Tổng thực lĩnh của lô; = <paramref name="FileTotal"/> + <paramref name="ExcludedTotal"/> (B6).</param>
public sealed record BankFileExportResultDto(IReadOnlyList<PaymentBatchFileViewDto> Files, IReadOnlyList<PaymentExclusionDto> Excluded, decimal BatchTotal,
    decimal FileTotal, decimal ExcludedTotal);

public sealed record BankTransferLineViewDto(Guid Id, Guid EmployeeId, string EmployeeCode, string EmployeeName, string AccountNumber, string HolderName,
    decimal Amount, string Content, string Status, string? BankReference, string? FailureReason);

public sealed record BankTransferOrderViewDto(Guid Id, Guid PaymentBatchId, string BankCode, string BankName, string Connector, string? Provider,
    string ClientReference, string Status, int LineCount, decimal TotalAmount, string? BankReference, string? Message, DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt, DateTimeOffset? CheckedAt, DateTimeOffset? CompletedAt, IReadOnlyList<BankTransferLineViewDto> Lines,
    IReadOnlyList<PaymentExclusionDto> Excluded);

[AllowAuthenticated] // PAY.BankFile.Manage hoặc PAY.BankFile.Export (phạm vi công ty) – kiểm trong handler
public sealed record ListBankFileTemplatesQuery : IQuery<IReadOnlyList<BankFileTemplateViewDto>>;

[RequirePermission(PayrollPermissions.BankFileManage)]
public sealed record CreateBankFileTemplateCommand(SaveBankFileTemplateRequest Template) : ICommand<BankFileTemplateViewDto>;

[RequirePermission(PayrollPermissions.BankFileManage)]
public sealed record UpdateBankFileTemplateCommand(Guid Id, byte[] RowVersion, SaveBankFileTemplateRequest Template) : ICommand<BankFileTemplateViewDto>;

/// <summary>Tạo mẫu khởi tạo cho ngân hàng chưa có mẫu (không phải mẫu chính thức – phải đối chiếu trước khi dùng).</summary>
[RequirePermission(PayrollPermissions.BankFileManage)]
public sealed record CreateDefaultBankFileTemplatesCommand : ICommand<IReadOnlyList<BankFileTemplateViewDto>>;

[RequirePermission(PayrollPermissions.BankFileExport)]
public sealed record ExportBankFileCommand(Guid BatchId, Guid TemplateId) : ICommand<BankFileExportResultDto>;

[AllowAuthenticated] // PAY.BankFile.Export hoặc PAY.PaymentBatch.Manage – kiểm trong handler
public sealed record ListPaymentBatchFilesQuery(Guid BatchId) : IQuery<IReadOnlyList<PaymentBatchFileViewDto>>;

public sealed record PaymentBatchFileContent(string Name, string ContentType, byte[] Content);

[RequirePermission(PayrollPermissions.BankFileExport)]
public sealed record GetPaymentBatchFileQuery(Guid FileId) : IQuery<PaymentBatchFileContent>;

[RequirePermission(PayrollPermissions.BankTransferSend)]
public sealed record SendBankTransferCommand(Guid BatchId, string BankCode) : ICommand<BankTransferOrderViewDto>;

[AllowAuthenticated] // PAY.PaymentBatch.Manage hoặc PAY.BankTransfer.Send – kiểm trong handler
public sealed record ListBankTransferOrdersQuery(Guid BatchId) : IQuery<IReadOnlyList<BankTransferOrderViewDto>>;

/// <summary>Hỏi ngân hàng trạng thái lệnh (đối soát) – không gửi lại lệnh.</summary>
[AllowAuthenticated] // PAY.PaymentBatch.Manage hoặc PAY.BankTransfer.Send – kiểm trong handler
public sealed record CheckBankTransferOrderCommand(Guid OrderId) : ICommand<BankTransferOrderViewDto>;

/// <summary>Ghi kết quả lô theo kết quả ngân hàng: đủ hoặc một phần (người chưa nhận = dòng lỗi + người không có trong lệnh) – G7, G8.</summary>
[RequirePermission(PayrollPermissions.PaymentManage)]
public sealed record ReconcileBatchFromBankCommand(Guid BatchId, byte[] RowVersion) : ICommand<PaymentBatchDto>;

/// <summary>
/// Dựng các dòng chi của lô cho một ngân hàng: dòng chi của lô (rà soát A1 – chỉ phần chưa chi ở lô trước), tài khoản nhận lương đang dùng, loại người đã
/// chi qua ngân hàng ở lệnh trước của kỳ.
/// </summary>
internal sealed class PaymentRowBuilder(IPayrollDbContext db, IHumanResourceModuleApi humanResource)
{
    public async Task<(List<PaymentRow> Rows, List<PaymentExclusionDto> Excluded, decimal BatchTotal)> BuildAsync(PaymentBatch batch, string bankCode,
        CancellationToken cancellationToken)
    {
        var lines = await db.PaymentBatchLines.AsNoTracking().Where(l => l.PaymentBatchId == batch.Id && l.Status != PaymentBatchLineStatus.Cancelled)
            .Select(l => new { l.EmployeeId, NetAmount = l.Amount }).ToListAsync(cancellationToken);
        var ids = lines.Select(l => l.EmployeeId).ToList();
        var contacts = (await humanResource.GetEmployeeContactsAsync(ids, DateOnly.MinValue, cancellationToken)).ToDictionary(c => c.EmployeeId);
        var accounts = await humanResource.GetSalaryAccountsAsync(ids, cancellationToken);
        // Chống chi trùng: người đã có dòng "đã chi" trong lệnh hoàn tất của bất kỳ lô nào cùng kỳ.
        var batchIds = db.PaymentBatches.Where(b => b.PayrollPeriodId == batch.PayrollPeriodId).Select(b => b.Id);
        var paid = (await (from l in db.BankTransferLines
                           join o in db.BankTransferOrders on l.BankTransferOrderId equals o.Id
                           where batchIds.Contains(o.PaymentBatchId) && l.Status == BankTransferLineStatus.Paid
                           select l.EmployeeId).ToListAsync(cancellationToken)).ToHashSet();
        var rows = new List<PaymentRow>();
        var excluded = new List<PaymentExclusionDto>();
        foreach (var line in lines.OrderBy(l => contacts.GetValueOrDefault(l.EmployeeId)?.Code, StringComparer.Ordinal))
        {
            var code = contacts.GetValueOrDefault(line.EmployeeId)?.Code ?? "";
            var name = contacts.GetValueOrDefault(line.EmployeeId)?.Name ?? "";
            accounts.TryGetValue(line.EmployeeId, out var account);
            var reason = paid.Contains(line.EmployeeId) ? Texts.T("Đã chi qua ngân hàng ở lệnh trước của kỳ này.")
                : account is null ? Texts.T("Chưa có tài khoản nhận lương được duyệt.")
                : !account.BankCode.Equals(bankCode, StringComparison.OrdinalIgnoreCase)
                    ? Texts.F("Tài khoản nhận lương ở ngân hàng khác ({0}).", BankCatalog.Find(account.BankCode)?.ShortName ?? account.BankCode)
                    : null;
            if (reason is null)
                rows.Add(new PaymentRow(line.EmployeeId, code, name, account!.BankCode, account.AccountNumber, account.HolderName, line.NetAmount));
            else excluded.Add(new PaymentExclusionDto(line.EmployeeId, code, name, line.NetAmount, reason));
        }
        return (rows, excluded, lines.Sum(l => l.NetAmount));
    }
}

internal sealed class BankPaymentHandlers(
    IPayrollDbContext db,
    ICurrentUser currentUser,
    PayAccess access,
    PaymentRowBuilder rows,
    IAttendanceModuleApi attendance,
    IHumanResourceModuleApi humanResource,
    ITabularDocumentWriter writer,
    IFileStore files,
    IBankGateway banks,
    BankTransferService transfers,
    TimeProvider clock) :
    IQueryHandler<ListBankFileTemplatesQuery, IReadOnlyList<BankFileTemplateViewDto>>,
    ICommandHandler<CreateBankFileTemplateCommand, BankFileTemplateViewDto>,
    ICommandHandler<UpdateBankFileTemplateCommand, BankFileTemplateViewDto>,
    ICommandHandler<CreateDefaultBankFileTemplatesCommand, IReadOnlyList<BankFileTemplateViewDto>>,
    ICommandHandler<ExportBankFileCommand, BankFileExportResultDto>,
    IQueryHandler<ListPaymentBatchFilesQuery, IReadOnlyList<PaymentBatchFileViewDto>>,
    IQueryHandler<GetPaymentBatchFileQuery, PaymentBatchFileContent>,
    ICommandHandler<SendBankTransferCommand, BankTransferOrderViewDto>,
    IQueryHandler<ListBankTransferOrdersQuery, IReadOnlyList<BankTransferOrderViewDto>>,
    ICommandHandler<CheckBankTransferOrderCommand, BankTransferOrderViewDto>,
    ICommandHandler<ReconcileBatchFromBankCommand, PaymentBatchDto>
{
    /// <summary>Có ít nhất một trong các quyền ở phạm vi toàn công ty.</summary>
    private async Task<Result> AnyAsync(CancellationToken cancellationToken, params string[] codes)
    {
        Result last = PayAccess.CompanyScopeRequired;
        foreach (var code in codes)
            if ((last = await access.RequireCompanyWideAsync(code, cancellationToken)).IsSuccess) return last;
        return last;
    }

    // ---- Mẫu tệp ----

    public async Task<Result<IReadOnlyList<BankFileTemplateViewDto>>> Handle(ListBankFileTemplatesQuery query, CancellationToken cancellationToken)
    {
        var allowed = await AnyAsync(cancellationToken, PayrollPermissions.BankFileManage, PayrollPermissions.BankFileExport);
        if (allowed.IsFailure) return allowed.Error;
        var items = await db.BankFileTemplates.AsNoTracking().OrderBy(t => t.BankCode).ThenBy(t => t.Name).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<BankFileTemplateViewDto>>(items.Select(View).ToList());
    }

    public async Task<Result<BankFileTemplateViewDto>> Handle(CreateBankFileTemplateCommand command, CancellationToken cancellationToken)
    {
        var allowed = await access.RequireCompanyWideAsync(PayrollPermissions.BankFileManage, cancellationToken);
        if (allowed.IsFailure) return allowed.Error;
        var t = command.Template;
        var template = BankFileTemplate.Create(currentUser.CompanyId, t.BankCode, t.Name, t.Format, t.Columns ?? [], t.ContentTemplate, t.MaxRows, t.IsActive, t.Note);
        db.BankFileTemplates.Add(template);
        await db.SaveChangesAsync(cancellationToken);
        return View(template);
    }

    public async Task<Result<BankFileTemplateViewDto>> Handle(UpdateBankFileTemplateCommand command, CancellationToken cancellationToken)
    {
        var allowed = await access.RequireCompanyWideAsync(PayrollPermissions.BankFileManage, cancellationToken);
        if (allowed.IsFailure) return allowed.Error;
        var template = await db.BankFileTemplates.FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken);
        if (template is null) return CommonErrors.NotFound(nameof(BankFileTemplate));
        var version = db.CheckAndTrackVersion(template, command.RowVersion); // B10: bản cũ → 409
        if (version.IsFailure) return version.Error;
        var t = command.Template;
        template.Set(t.BankCode, t.Name, t.Format, t.Columns ?? [], t.ContentTemplate, t.MaxRows, t.IsActive, t.Note);
        await db.SaveChangesAsync(cancellationToken);
        return View(template);
    }

    public async Task<Result<IReadOnlyList<BankFileTemplateViewDto>>> Handle(CreateDefaultBankFileTemplatesCommand command, CancellationToken cancellationToken)
    {
        var allowed = await access.RequireCompanyWideAsync(PayrollPermissions.BankFileManage, cancellationToken);
        if (allowed.IsFailure) return allowed.Error;
        var existing = (await db.BankFileTemplates.Select(t => t.BankCode).Distinct().ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var created = BankFileTemplate.Defaults(currentUser.CompanyId).Where(t => !existing.Contains(t.BankCode)).ToList();
        db.BankFileTemplates.AddRange(created);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success<IReadOnlyList<BankFileTemplateViewDto>>(created.Select(View).ToList());
    }

    // ---- Tệp chi lương ----

    public async Task<Result<BankFileExportResultDto>> Handle(ExportBankFileCommand command, CancellationToken cancellationToken)
    {
        var allowed = await access.RequireCompanyWideAsync(PayrollPermissions.BankFileExport, cancellationToken);
        if (allowed.IsFailure) return allowed.Error;
        var batch = await db.PaymentBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == command.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        var period = await db.PayrollPeriods.AsNoTracking().FirstAsync(p => p.Id == batch.PayrollPeriodId, cancellationToken);
        if (!period.IsApproved) return PayrollErrors.PeriodNotApproved; // B4
        if (!batch.IsOpen) return BankFileErrors.BatchNotOpen;
        var template = await db.BankFileTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == command.TemplateId && t.IsActive, cancellationToken);
        if (template is null) return CommonErrors.NotFound(nameof(BankFileTemplate));

        var (payRows, excluded, batchTotal) = await rows.BuildAsync(batch, template.BankCode, cancellationToken);
        if (payRows.Count == 0) return BankFileErrors.NothingToPay;
        var start = (await attendance.GetPeriodAsync(period.AttendancePeriodId, cancellationToken))?.StartDate ?? DateOnly.FromDateTime(batch.CreatedAt.Date);
        var columns = template.GetColumns();
        var size = template.MaxRows ?? payRows.Count; // B9: vượt giới hạn dòng → tách nhiều tệp
        var stored = new List<PaymentBatchFile>();
        var parts = payRows.Chunk(size).ToList();
        var extension = template.Format == BankFileTemplateFormat.Xlsx ? "xlsx" : "csv";
        for (var p = 0; p < parts.Count; p++)
        {
            var first = p * size;
            var table = new ExportTable(columns.Select(c => c.Header).ToList(), parts[p].Select((r, i) =>
            {
                var content = BankFileTemplate.RenderContent(template.ContentTemplate, start.Year, start.Month, batch.Number, r.EmployeeCode, r.EmployeeName);
                return (IReadOnlyList<string?>)columns.Select(c => (string?)BankFileTemplate.Cell(c.Field, first + i + 1, r, content)).ToList();
            }).ToList());
            var bytes = writer.Write(new TabularDocument(template.Name, [], [new DocumentSection("Chi luong", table)]) { DataOnly = true },
                template.Format == BankFileTemplateFormat.Xlsx ? ExportFormat.Xlsx : ExportFormat.Csv);
            var put = await files.PutAsync(currentUser.CompanyId, new MemoryStream(bytes), cancellationToken);
            var name = $"chi-luong-{template.BankCode.ToLowerInvariant()}-{Slug(batch.Number)}{(parts.Count > 1 ? $"-{p + 1}" : "")}.{extension}";
            stored.Add(PaymentBatchFile.Create(currentUser.CompanyId, batch.Id, template.Id, p + 1, name, put.StorageKey, put.Sha256, parts[p].Length,
                parts[p].Sum(r => r.Amount)));
        }
        db.PaymentBatchFiles.AddRange(stored);
        db.RecordAccess("Payment_Batch", batch.Id, "Export_Bank_File", new
        {
            batch.Number, template = template.Name, files = stored.Count, rows = payRows.Count, total = payRows.Sum(r => r.Amount), excluded = excluded.Count,
        });
        await db.SaveChangesAsync(cancellationToken);
        return new BankFileExportResultDto(stored.Select(View).ToList(), excluded, batchTotal, payRows.Sum(r => r.Amount), excluded.Sum(e => e.Amount));
    }

    private static string Slug(string value) => new(value.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-').ToArray());

    public async Task<Result<IReadOnlyList<PaymentBatchFileViewDto>>> Handle(ListPaymentBatchFilesQuery query, CancellationToken cancellationToken)
    {
        var allowed = await AnyAsync(cancellationToken, PayrollPermissions.BankFileExport, PayrollPermissions.PaymentManage);
        if (allowed.IsFailure) return allowed.Error;
        var items = await db.PaymentBatchFiles.AsNoTracking().Where(f => f.PaymentBatchId == query.BatchId).OrderBy(f => f.CreatedAt).ThenBy(f => f.Part)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PaymentBatchFileViewDto>>(items.Select(View).ToList());
    }

    public async Task<Result<PaymentBatchFileContent>> Handle(GetPaymentBatchFileQuery query, CancellationToken cancellationToken)
    {
        var allowed = await access.RequireCompanyWideAsync(PayrollPermissions.BankFileExport, cancellationToken);
        if (allowed.IsFailure) return allowed.Error;
        var file = await db.PaymentBatchFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == query.FileId, cancellationToken);
        if (file is null) return CommonErrors.NotFound(nameof(PaymentBatchFile));
        await using var stream = await files.OpenReadAsync(file.StorageKey, cancellationToken);
        if (stream is null) return CommonErrors.NotFound(nameof(PaymentBatchFile));
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        db.RecordAccess("Payment_Batch_File", file.Id, "Download", new { file.Name, file.Sha256 });
        await db.SaveChangesAsync(cancellationToken);
        return new PaymentBatchFileContent(file.Name, file.Name.EndsWith(".xlsx", StringComparison.Ordinal)
            ? ExportFormats.ContentType(ExportFormat.Xlsx) : ExportFormats.ContentType(ExportFormat.Csv), buffer.ToArray());
    }

    // ---- Lệnh chi qua API ----

    public async Task<Result<BankTransferOrderViewDto>> Handle(SendBankTransferCommand command, CancellationToken cancellationToken)
    {
        var allowed = await access.RequireCompanyWideAsync(PayrollPermissions.BankTransferSend, cancellationToken); // G2
        if (allowed.IsFailure) return allowed.Error;
        var batch = await db.PaymentBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == command.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        var period = await db.PayrollPeriods.AsNoTracking().FirstAsync(p => p.Id == batch.PayrollPeriodId, cancellationToken);
        if (!period.IsApproved) return PayrollErrors.PeriodNotApproved; // G1
        if (!batch.IsOpen) return BankFileErrors.BatchNotOpen;
        if (batch.CreatedByUserId == currentUser.UserId) return BankFileErrors.SameMaker; // G12: hai người
        var bank = BankCatalog.Find(command.BankCode);
        if (bank is null) return BankFileErrors.BankNotInCatalog;
        if (await db.BankTransferOrders.AnyAsync(o => o.PaymentBatchId == batch.Id && o.BankCode == bank.Code
                                                       && (o.Status == BankTransferOrderStatus.Prepared || o.Status == BankTransferOrderStatus.Sending
                                                           || o.Status == BankTransferOrderStatus.Pending_Bank_Approval || o.Status == BankTransferOrderStatus.Unknown),
                cancellationToken))
            return BankFileErrors.OrderOpen; // G4
        var connection = banks.Status(bank.Code); // G10: chưa cấu hình / giả lập trên Production → không lập lệnh
        if (!connection.CanSubmit)
            return Error.BusinessRule("PAY_BANK_NOT_CONNECTED", connection.Problem ?? "Chưa có kết nối API chi lương cho ngân hàng này.");

        var (payRows, excluded, _) = await rows.BuildAsync(batch, bank.Code, cancellationToken); // G3
        if (payRows.Count == 0) return BankFileErrors.NothingToPay;
        var start = (await attendance.GetPeriodAsync(period.AttendancePeriodId, cancellationToken))?.StartDate ?? DateOnly.FromDateTime(batch.CreatedAt.Date);
        var template = await db.BankFileTemplates.AsNoTracking().Where(t => t.BankCode == bank.Code && t.IsActive).OrderBy(t => t.CreatedAt)
            .Select(t => t.ContentTemplate).FirstOrDefaultAsync(cancellationToken) ?? "Luong T{MM}/{yyyy} {EmployeeCode}";
        var mode = Enum.Parse<BankTransferOrderConnector>(connection.Mode);
        var reference = $"EMS{clock.GetUtcNow():yyMMddHHmmss}{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var order = BankTransferOrder.Create(currentUser.CompanyId, batch.Id, bank.Code, mode, connection.Provider, reference, payRows.Count,
            payRows.Sum(r => r.Amount));
        db.BankTransferOrders.Add(order);
        foreach (var row in payRows)
            db.BankTransferLines.Add(BankTransferLine.Create(currentUser.CompanyId, order.Id, row,
                BankFileTemplate.RenderContent(template, start.Year, start.Month, batch.Number, row.EmployeeCode, row.EmployeeName)));
        order.Queue(); // Outbox cùng transaction (quy tắc 8) – Worker gửi sang ngân hàng
        db.RecordAccess("Bank_Transfer_Order", order.Id, "Prepare", new
        {
            batch.Number, bank = bank.Code, mode = connection.Mode, reference, rows = payRows.Count, total = payRows.Sum(r => r.Amount), excluded = excluded.Count,
        });
        await db.SaveChangesAsync(cancellationToken);
        return (await transfers.ViewsAsync([order], cancellationToken))[0] with { Excluded = excluded };
    }

    public async Task<Result<IReadOnlyList<BankTransferOrderViewDto>>> Handle(ListBankTransferOrdersQuery query, CancellationToken cancellationToken)
    {
        var allowed = await AnyAsync(cancellationToken, PayrollPermissions.PaymentManage, PayrollPermissions.BankTransferSend);
        if (allowed.IsFailure) return allowed.Error;
        var orders = await db.BankTransferOrders.AsNoTracking().Where(o => o.PaymentBatchId == query.BatchId).OrderBy(o => o.CreatedAt)
            .ToListAsync(cancellationToken);
        return Result.Success(await transfers.ViewsAsync(orders, cancellationToken));
    }

    public async Task<Result<BankTransferOrderViewDto>> Handle(CheckBankTransferOrderCommand command, CancellationToken cancellationToken)
    {
        var allowed = await AnyAsync(cancellationToken, PayrollPermissions.PaymentManage, PayrollPermissions.BankTransferSend);
        if (allowed.IsFailure) return allowed.Error;
        if (!await db.BankTransferOrders.AnyAsync(o => o.Id == command.OrderId, cancellationToken)) return CommonErrors.NotFound(nameof(BankTransferOrder));
        await transfers.CheckAsync(command.OrderId, force: true, cancellationToken);
        var order = await db.BankTransferOrders.AsNoTracking().FirstAsync(o => o.Id == command.OrderId, cancellationToken);
        return (await transfers.ViewsAsync([order], cancellationToken))[0];
    }

    public async Task<Result<PaymentBatchDto>> Handle(ReconcileBatchFromBankCommand command, CancellationToken cancellationToken)
    {
        var allowed = await access.RequireCompanyWideAsync(PayrollPermissions.PaymentManage, cancellationToken);
        if (allowed.IsFailure) return allowed.Error;
        var batch = await db.PaymentBatches.FirstOrDefaultAsync(b => b.Id == command.BatchId, cancellationToken);
        if (batch is null) return CommonErrors.NotFound(nameof(PaymentBatch));
        var version = db.CheckAndTrackVersion(batch, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!batch.IsOpen) return BankFileErrors.BatchNotOpen;
        var orders = await db.BankTransferOrders.AsNoTracking().Where(o => o.PaymentBatchId == batch.Id).ToListAsync(cancellationToken);
        if (orders.Any(o => o.IsOpen)) return BankFileErrors.OrdersPending;
        if (!orders.Any(o => o.Status == BankTransferOrderStatus.Completed)) return BankFileErrors.NoCompletedOrder;

        var period = await db.PayrollPeriods.FirstAsync(p => p.Id == batch.PayrollPeriodId, cancellationToken);
        // Rà soát A1: kết quả theo từng dòng chi của lô – người có dòng ngân hàng "đã chi" (lệnh của bất kỳ lô nào cùng kỳ) → đã chi, còn lại → chưa nhận.
        var batchIds = await db.PaymentBatches.AsNoTracking().Where(b => b.PayrollPeriodId == batch.PayrollPeriodId).Select(b => b.Id)
            .ToListAsync(cancellationToken);
        var paid = await PaymentLedger.BankPaidEmployeesAsync(db, batchIds, cancellationToken);
        var lines = await db.PaymentBatchLines.Where(l => l.PaymentBatchId == batch.Id && l.Status == PaymentBatchLineStatus.Pending)
            .ToListAsync(cancellationToken);
        foreach (var line in lines)
            if (paid.Contains(line.EmployeeId)) line.MarkPaid();
            else line.MarkUnpaid();
        var unpaid = lines.Where(l => l.Status == PaymentBatchLineStatus.Unpaid).Select(l => l.EmployeeId).Distinct().ToList();
        var fullyPaid = unpaid.Count == 0;
        batch.Reconcile(fullyPaid, clock.GetUtcNow());
        period.PaymentResult(await PaymentLedger.PeriodFullyPaidAsync(db, period.Id, lines, cancellationToken)); // A4
        db.RecordAccess("Payment_Batch", batch.Id, "Reconcile_From_Bank", new { batch.Number, fullyPaid, unpaid, orders = orders.Select(o => o.ClientReference) });
        await db.SaveChangesAsync(cancellationToken);
        return batch.ToDto();
    }

    private static BankFileTemplateViewDto View(BankFileTemplate t) => new(t.Id, t.BankCode, BankCatalog.Find(t.BankCode)?.ShortName ?? t.BankCode, t.Name,
        t.Format.ToString(), t.GetColumns(), t.ContentTemplate, t.MaxRows, t.IsActive, t.Note, Convert.ToBase64String(t.RowVersion));

    private static PaymentBatchFileViewDto View(PaymentBatchFile f) => new(f.Id, f.PaymentBatchId, f.BankFileTemplateId, f.Part, f.Name, f.Sha256, f.RowCount,
        f.TotalAmount, f.CreatedAt);
}
