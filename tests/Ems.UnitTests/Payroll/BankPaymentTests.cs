using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Banking;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Payroll.Application;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Application.Policies;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Payroll;

/// <summary>
/// Chi lương qua ngân hàng (kế hoạch bước 7 – chủ dự án chốt 2026-12-06): tệp chi lương theo mẫu (B4–B7, B9, B10) và lệnh chi qua API (G1–G8, G10, G12) với
/// ngân hàng giả (<see cref="FakeBankGateway"/>). Bốn nhân viên, mỗi người thực lĩnh 17.400.000: NV01, NV02 có tài khoản Vietcombank, NV03 chưa có tài khoản,
/// NV04 có tài khoản BIDV. Dữ liệu giả.
/// </summary>
public sealed class BankPaymentTests : IDisposable
{
    private readonly TestApp _app = new();
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private readonly Dictionary<string, Guid> _employees = [];
    private Guid _maker;
    private const decimal Net = 17_400_000m;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private const string Formula = """
        { "standardDays": 26, "baseSalaryByPosition": { "DD": 26000000 }, "deductions": [ { "code": "BHXH", "rate": 0.1 } ] }
        """;

    /// <summary>Kỳ lương tháng 11 đã duyệt + lô chi LC-01 do <see cref="_maker"/> lập.</summary>
    private async Task<(PayrollPeriodViewDto Period, PaymentBatchDto Batch)> SeedAsync()
    {
        _maker = _app.User.UserId;
        var unit = (await _app.Send(new CreateDepartmentCommand("KN", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        foreach (var (code, name) in new[] { ("NV01", "Nguyễn An"), ("NV02", "Trần Bình"), ("NV03", "Lê Chi"), ("NV04", "Phạm Dũng") })
        {
            var id = (await _app.Send(new CreateEmployeeCommand(code, name, null, null, null, null, null))).Value.Id;
            await _app.Send(new CreateAssignmentCommand(id, position, unit, true, new DateOnly(2025, 1, 1), null));
            _employees[code] = id;
        }
        await AccountAsync("NV01", "VCB", "1111111111", "NGUYEN AN");
        await AccountAsync("NV02", "VCB", "2222222222", "TRAN BINH");
        await AccountAsync("NV04", "BIDV", "4444444444", "PHAM DUNG");

        var shift = (await _app.Send(new CreateWorkShiftCommand("HC", "HC", new TimeOnly(8, 0), new TimeOnly(17, 0), false, 60))).Value.Id;
        await _app.Send(new AssignShiftsCommand([.. _employees.Values], shift, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 22)));
        var attendance = (await _app.Send(new CreateAttendancePeriodCommand("CONG-11", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 28)))).Value;
        await _app.Send(new ImportAttendanceRawCommand("MAY", _employees.Keys.SelectMany(code => Enumerable.Range(2, 20).SelectMany(d => new[]
        {
            new RawPunchRequest(code, $"{code}-{d}-in", new DateTimeOffset(2026, 11, d, 8, 0, 0, Vn), null),
            new RawPunchRequest(code, $"{code}-{d}-out", new DateTimeOffset(2026, 11, d, 17, 0, 0, Vn), null),
        })).ToList()));
        await _app.Send(new CalculateAttendancePeriodCommand(attendance.Id, null));
        var current = (await _app.Send(new ListAttendancePeriodsQuery("CONG-11"))).Value.Single();
        Assert.True((await _app.Send(new CloseAttendancePeriodCommand(attendance.Id, V(current.RowVersion)))).IsSuccess);

        var policy = (await _app.Send(new CreateSalaryPolicyCommand("CS1", new DateOnly(2026, 1, 1), Formula))).Value;
        await _app.Send(new TestSalaryPolicyCommand(policy.Id, V(policy.RowVersion), [new PolicyTestCase("DD", 26, 0, 0, 0, null)]));
        await _app.ApproveAsync("Salary_Policy", policy.Id);
        var period = (await _app.Send(new CreatePayrollPeriodCommand("L11", "CONG-11", "CS1"))).Value;
        Assert.True((await _app.Send(new CalculatePayrollPeriodCommand(period.Id))).IsSuccess);
        await _app.ApproveAsync("Payroll_Period", period.Id);
        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        return ((await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value, batch);
    }

    private Task AccountAsync(string code, string bank, string number, string holder) => _app.Hr(async db =>
    {
        var request = EmployeeChangeRequest.CreateBankAccount(_app.User.CompanyId, _employees[code], null, "x", "Dữ liệu thử");
        db.EmployeeChangeRequests.Add(request);
        var account = EmployeeBankAccount.Create(_app.User.CompanyId, _employees[code], request.Id, bank, number, holder, holder,
            new BankNameCheck(EmployeeBankAccountNameCheck.Not_Checked, null));
        account.Activate(_app.Clock.GetUtcNow());
        db.EmployeeBankAccounts.Add(account);
        return await db.SaveChangesAsync();
    });

    private async Task<BankFileTemplateViewDto> TemplateAsync(string bank, BankFileTemplateFormat format = BankFileTemplateFormat.Csv, int? maxRows = null) =>
        (await _app.Send(new CreateBankFileTemplateCommand(new SaveBankFileTemplateRequest(bank, $"Mẫu {bank}", format,
            [new("STT", BankFileFields.Sequence), new("So TK", BankFileFields.AccountNumber), new("Ten", BankFileFields.HolderName),
                new("So tien", BankFileFields.Amount), new("Noi dung", BankFileFields.Content)],
            "Luong T{MM}/{yyyy} {EmployeeCode}", maxRows, true, null)))).Value;

    private async Task<string> FileTextAsync(Guid fileId) => Encoding.UTF8.GetString((await _app.Send(new GetPaymentBatchFileQuery(fileId))).Value.Content);

    /// <summary>Người gửi lệnh khác người lập lô (G12).</summary>
    private void AsSender() => _app.User.UserId = Guid.NewGuid();

    private Task<BankSendOutcome> WorkerSendAsync(Guid orderId) =>
        _app.WithScope(sp => sp.GetRequiredService<BankTransferService>().SendAsync(orderId, CancellationToken.None));

    private Task<BankTransferOrder> OrderAsync(Guid id) => _app.Pay(db => db.BankTransferOrders.SingleAsync(o => o.Id == id));

    // ---- Mẫu tệp ----

    [Fact]
    public async Task B10_template_update_with_stale_row_version_conflicts_and_defaults_are_created_once()
    {
        var created = (await _app.Send(new CreateDefaultBankFileTemplatesCommand())).Value;
        Assert.Equal(["VBA", "CTG", "BIDV", "VCB"], created.Select(t => t.BankCode));
        Assert.All(created, t => Assert.Contains("CHƯA đối chiếu", t.Note));
        Assert.Empty((await _app.Send(new CreateDefaultBankFileTemplatesCommand())).Value);

        var vcb = created.Single(t => t.BankCode == "VCB");
        var request = new SaveBankFileTemplateRequest("VCB", "Mẫu VCB đã đối chiếu", BankFileTemplateFormat.Xlsx, vcb.Columns, vcb.ContentTemplate, 500, true,
            "Đã đối chiếu");
        var updated = (await _app.Send(new UpdateBankFileTemplateCommand(vcb.Id, V(vcb.RowVersion), request))).Value;
        Assert.Equal(500, updated.MaxRows);
        var stale = await _app.Send(new UpdateBankFileTemplateCommand(vcb.Id, [9, 9, 9, 9], request)); // InMemory không tự đổi Row_Version
        Assert.Equal((ErrorType.PreconditionFailed, "VERSION_MISMATCH"), (stale.Error.Type, stale.Error.Code));
        Assert.Equal("columns", (await _app.Send(new CreateBankFileTemplateCommand(request with { Columns = [new("STT", BankFileFields.Sequence)] })))
            .Error.FieldErrors!.Keys.Single()); // thiếu cột số TK / số tiền

        _app.Permissions.Denied.Add(PayrollPermissions.BankFileManage);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new CreateDefaultBankFileTemplatesCommand())).Error.Type);
    }

    // ---- Tệp chi lương ----

    [Fact]
    public async Task B5_B6_file_contains_bank_rows_excluded_are_listed_totals_match_and_payroll_unchanged()
    {
        var (period, batch) = await SeedAsync();
        var template = await TemplateAsync("VCB");
        var result = (await _app.Send(new ExportBankFileCommand(batch.Id, template.Id))).Value;

        var file = Assert.Single(result.Files);
        Assert.Equal((2, 2 * Net), (file.RowCount, file.TotalAmount));
        Assert.Equal([("NV03", "Chưa có tài khoản nhận lương được duyệt."), ("NV04", "Tài khoản nhận lương ở ngân hàng khác (BIDV).")],
            result.Excluded.Select(e => (e.EmployeeCode, e.Reason)));
        Assert.Equal((4 * Net, 2 * Net, 2 * Net), (result.BatchTotal, result.FileTotal, result.ExcludedTotal)); // tổng tệp + loại ra = tổng lô

        var content = (await _app.Send(new GetPaymentBatchFileQuery(file.Id))).Value.Content;
        Assert.Equal(Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(), file.Sha256.ToLowerInvariant());
        var lines = Encoding.UTF8.GetString(content).TrimStart('﻿').Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        Assert.Equal(["STT,So TK,Ten,So tien,Noi dung", "1,1111111111,NGUYEN AN,17400000,LUONG T11/2026 NV01", "2,2222222222,TRAN BINH,17400000,LUONG T11/2026 NV02"],
            lines);
        Assert.Equal(period.RowVersion, (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value.RowVersion); // kỳ lương không đổi
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Export_Bank_File" && a.ResourceId == batch.Id)));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Download" && a.ResourceType == "Payment_Batch_File")));
    }

    [Fact]
    public async Task B9_rows_beyond_template_limit_are_split_into_parts_and_xlsx_has_header_on_first_row()
    {
        var (_, batch) = await SeedAsync();
        var csv = await TemplateAsync("VCB", maxRows: 1);
        var parts = (await _app.Send(new ExportBankFileCommand(batch.Id, csv.Id))).Value.Files;
        Assert.Equal([(1, 1), (2, 1)], parts.Select(f => (f.Part, f.RowCount)));
        Assert.StartsWith("1,1111111111", (await FileTextAsync(parts[0].Id)).Split('\n')[1]);
        Assert.StartsWith("2,2222222222", (await FileTextAsync(parts[1].Id)).Split('\n')[1]); // số thứ tự liên tục giữa các tệp

        var xlsx = await TemplateAsync("BIDV", BankFileTemplateFormat.Xlsx);
        var book = (await _app.Send(new ExportBankFileCommand(batch.Id, xlsx.Id))).Value.Files.Single();
        using var stream = new MemoryStream((await _app.Send(new GetPaymentBatchFileQuery(book.Id))).Value.Content);
        var sheet = _app.WithScope(sp => Task.FromResult(sp.GetRequiredService<Ems.BuildingBlocks.Application.Exports.ISpreadsheetReader>().ReadFirstSheet(stream)))
            .Result;
        Assert.Equal((1, "STT"), (sheet[0].Line, sheet[0].Fields[0]));
        Assert.Equal("4444444444", sheet[1].Fields[1]);
        Assert.Equal(3, (await _app.Send(new ListPaymentBatchFilesQuery(batch.Id))).Value.Count); // 2 tệp CSV + 1 xlsx
    }

    [Fact]
    public async Task B4_B7_export_needs_open_batch_and_permission()
    {
        var (_, batch) = await SeedAsync();
        var template = await TemplateAsync("VCB");
        _app.Permissions.Denied.Add(PayrollPermissions.BankFileExport);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ExportBankFileCommand(batch.Id, template.Id))).Error.Type);
        _app.Permissions.Denied.Clear();
        await _app.Send(new ReconcilePaymentBatchCommand(batch.Id, V(batch.RowVersion), [], null));
        Assert.Equal("PAY_BATCH_NOT_OPEN", (await _app.Send(new ExportBankFileCommand(batch.Id, template.Id))).Error.Code);
    }

    // ---- Lệnh chi qua API ----

    [Fact]
    public async Task G12_G2_G10_sender_must_differ_from_maker_have_permission_and_a_working_connection()
    {
        var (_, batch) = await SeedAsync();
        Assert.Equal("PAY_BANK_SAME_MAKER", (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Error.Code);
        AsSender();
        _app.Permissions.Denied.Add(PayrollPermissions.BankTransferSend);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Error.Type);
        _app.Permissions.Denied.Clear();
        _app.Bank.StatusOf = code => new BankConnectionStatus(code, "Simulator", null, false, false, "Chế độ Giả lập không được dùng trên máy chủ Production.");
        var refused = (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Error;
        Assert.Equal(("PAY_BANK_NOT_CONNECTED", "Chế độ Giả lập không được dùng trên máy chủ Production."), (refused.Code, refused.Message));
        Assert.Equal("bankCode", (await _app.Send(new SendBankTransferCommand(batch.Id, "XYZ"))).Error.FieldErrors!.Keys.Single());
        Assert.False(await _app.Pay(db => db.BankTransferOrders.AnyAsync()));
    }

    [Fact]
    public async Task G3_G4_G8_order_is_queued_sent_by_worker_completed_and_batch_reconciled_as_paid()
    {
        var (period, batch) = await SeedAsync();
        AsSender();
        var order = (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Value;
        Assert.Equal(("Prepared", 2, 2 * Net), (order.Status, order.LineCount, order.TotalAmount));
        Assert.Equal(["NV03", "NV04"], order.Excluded.Select(e => e.EmployeeCode)); // G3
        Assert.All(order.Lines, l => Assert.StartsWith("••••", l.AccountNumber));
        Assert.True(await _app.Sys(db => db.OutboxEvents.AnyAsync(e => e.Payload.Contains("BankTransferOrderPrepared")))); // cùng transaction
        Assert.Empty(_app.Bank.Submitted); // chưa gọi ngân hàng khi lập lệnh
        Assert.Equal("PAY_BANK_ORDER_OPEN", (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Error.Code); // G4

        Assert.Equal(BankSendOutcome.Done, await WorkerSendAsync(order.Id));
        Assert.Equal(BankSendOutcome.Done, await WorkerSendAsync(order.Id)); // nhận lại sự kiện → không gửi lần hai
        var sent = Assert.Single(_app.Bank.Submitted);
        Assert.Equal((order.ClientReference, 2 * Net), (sent.ClientReference, sent.Total));
        Assert.Equal(["1111111111", "2222222222"], sent.Lines.Select(l => l.AccountNumber).Order());
        Assert.Equal(BankTransferOrderStatus.Pending_Bank_Approval, (await OrderAsync(order.Id)).Status);

        Assert.Equal("PAY_BANK_ORDERS_PENDING", (await _app.Send(new ReconcileBatchFromBankCommand(batch.Id, V(batch.RowVersion)))).Error.Code);
        var checkedOrder = (await _app.Send(new CheckBankTransferOrderCommand(order.Id))).Value;
        Assert.Equal("Completed", checkedOrder.Status);
        Assert.All(checkedOrder.Lines, l => Assert.Equal("Paid", l.Status));

        // NV04 (BIDV) chi bằng lệnh thứ hai; NV03 chưa có tài khoản → lô trả một phần.
        var bidv = (await _app.Send(new SendBankTransferCommand(batch.Id, "BIDV"))).Value;
        Assert.Equal(["NV01", "NV02", "NV03"], bidv.Excluded.Select(e => e.EmployeeCode).Order()); // NV01, NV02 đã chi ở lệnh trước – không chi trùng
        await WorkerSendAsync(bidv.Id);
        await _app.Send(new CheckBankTransferOrderCommand(bidv.Id));
        var reconciled = (await _app.Send(new ReconcileBatchFromBankCommand(batch.Id, V(batch.RowVersion)))).Value;
        Assert.Equal("Partially_Paid", reconciled.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Reconcile_From_Bank" && a.BeforeAfter!.Contains(_employees["NV03"].ToString()))));
        Assert.Equal("Partially_Paid", (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value.Status);
        Assert.Equal("PAY_BATCH_NOT_OPEN", (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Error.Code); // G1
    }

    [Fact]
    public async Task G8_all_paid_marks_batch_and_period_paid()
    {
        var (period, batch) = await SeedAsync();
        await AccountAsync("NV03", "VCB", "3333333333", "LE CHI");
        AsSender();
        var vcb = (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Value;
        var bidv = (await _app.Send(new SendBankTransferCommand(batch.Id, "BIDV"))).Value;
        foreach (var id in new[] { vcb.Id, bidv.Id })
        {
            await WorkerSendAsync(id);
            await _app.Send(new CheckBankTransferOrderCommand(id));
        }
        Assert.Equal("Paid", (await _app.Send(new ReconcileBatchFromBankCommand(batch.Id, V(batch.RowVersion)))).Value.Status);
        Assert.Equal("Paid", (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value.Status);
    }

    [Fact]
    public async Task G5_lost_response_is_unknown_not_resent_and_reconciliation_decides()
    {
        var (_, batch) = await SeedAsync();
        AsSender();
        _app.Bank.Submit = _ => new BankSubmitResult(BankSubmitOutcome.Unknown, Message: "Mất phản hồi khi gửi lệnh: timeout");
        var order = (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Value;
        Assert.Equal(BankSendOutcome.NeedsReconciliation, await WorkerSendAsync(order.Id));
        Assert.Equal(BankTransferOrderStatus.Unknown, (await OrderAsync(order.Id)).Status);
        Assert.Equal("PAY_BANK_ORDER_OPEN", (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Error.Code); // không lập lệnh mới khi chưa rõ

        // Đối soát: ngân hàng không có lệnh → Not_Received → được gửi lệnh mới (mã tham chiếu mới).
        _app.Bank.State = _ => new BankStatusResult(BankOrderState.NotFound);
        Assert.Equal("Not_Received", (await _app.Send(new CheckBankTransferOrderCommand(order.Id))).Value.Status);
        Assert.Single(_app.Bank.Submitted); // đối soát không gửi lại
        var again = (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Value;
        Assert.NotEqual(order.ClientReference, again.ClientReference);

        // Lệnh thứ hai cũng mất phản hồi nhưng ngân hàng thực ra đã nhận → đối soát chuyển sang chờ duyệt rồi hoàn tất.
        await WorkerSendAsync(again.Id);
        _app.Bank.State = o => new BankStatusResult(BankOrderState.Pending, "BANK-1");
        Assert.Equal("Pending_Bank_Approval", (await _app.Send(new CheckBankTransferOrderCommand(again.Id))).Value.Status);
        _app.Bank.State = o => new BankStatusResult(BankOrderState.Completed, "BANK-1", null, o!.Lines.Select(l => new BankLineResult(l.LineReference, true)).ToList());
        Assert.Equal("Completed", (await _app.Send(new CheckBankTransferOrderCommand(again.Id))).Value.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Send_Unknown")));
    }

    [Fact]
    public async Task G6_G7_rejected_order_keeps_batch_open_and_failed_lines_make_partial_payment()
    {
        var (_, batch) = await SeedAsync();
        var template = await TemplateAsync("VCB");
        AsSender();
        _app.Bank.Submit = _ => new BankSubmitResult(BankSubmitOutcome.Rejected, Message: "Sai tài khoản nguồn");
        var rejected = (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Value;
        await WorkerSendAsync(rejected.Id);
        Assert.Equal((BankTransferOrderStatus.Rejected, "Sai tài khoản nguồn"), ((await OrderAsync(rejected.Id)).Status, (await OrderAsync(rejected.Id)).Message));
        Assert.True((await _app.Send(new ExportBankFileCommand(batch.Id, template.Id))).IsSuccess); // vẫn chi được bằng tệp
        Assert.Equal("PAY_BANK_NO_COMPLETED_ORDER", (await _app.Send(new ReconcileBatchFromBankCommand(batch.Id, V(batch.RowVersion)))).Error.Code);

        _app.Bank.Submit = o => new BankSubmitResult(BankSubmitOutcome.Accepted, "BANK-2");
        var order = (await _app.Send(new SendBankTransferCommand(batch.Id, "VCB"))).Value;
        await WorkerSendAsync(order.Id);
        // Ngân hàng hoàn tất nhưng chưa trả đủ kết quả dòng → giữ nguyên, không đoán.
        _app.Bank.State = o => new BankStatusResult(BankOrderState.Completed, "BANK-2", null, [new BankLineResult(o!.Lines[0].LineReference, true)]);
        Assert.Equal("Pending_Bank_Approval", (await _app.Send(new CheckBankTransferOrderCommand(order.Id))).Value.Status);
        // Đủ kết quả: dòng NV02 lỗi.
        _app.Bank.State = o => new BankStatusResult(BankOrderState.Completed, "BANK-2", null, o!.Lines
            .Select(l => new BankLineResult(l.LineReference, l.AccountNumber != "2222222222", null, "Tài khoản đã đóng")).ToList());
        var done = (await _app.Send(new CheckBankTransferOrderCommand(order.Id))).Value;
        Assert.Equal(("NV02", "Failed", "Tài khoản đã đóng"), done.Lines.Where(l => l.Status != "Paid").Select(l => (l.EmployeeCode, l.Status, l.FailureReason))
            .Single());
        Assert.Equal("Partially_Paid", (await _app.Send(new ReconcileBatchFromBankCommand(batch.Id, V(batch.RowVersion)))).Value.Status);
    }

    [Fact]
    public void Transfer_order_state_machine_blocks_invalid_moves()
    {
        var order = BankTransferOrder.Create(Guid.NewGuid(), Guid.NewGuid(), "VCB", BankTransferOrderConnector.Simulator, null, "REF", 1, 1);
        var at = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        Assert.Throws<DomainException>(() => order.Complete(null, null, at)); // chưa gửi
        order.StartSending(at);
        order.Accepted("B", null);
        Assert.Throws<DomainException>(() => order.MarkNotReceived(null, at)); // ngân hàng đã nhận thì không thể "không có lệnh"
        order.Complete("B", null, at);
        Assert.Throws<DomainException>(() => order.Reject(null, at));
        Assert.Throws<DomainException>(() => BankTransferOrder.Create(Guid.NewGuid(), Guid.NewGuid(), "VCB", BankTransferOrderConnector.Simulator, null, "R", 0, 0));
    }

    public void Dispose() => _app.Dispose();
}
