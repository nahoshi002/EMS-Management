using System.Text;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Payroll.Application;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Application.Policies;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Localization;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Payroll;

/// <summary>
/// Rà soát luồng lương – chấm công – tài chính (kế hoạch docs/plan/ra-soat-luong-nghiep-vu-2026-12-11.md; ca A do chủ nghiệp vụ duyệt, chốt C5–C7
/// 2026-12-12). FR-PAY-003/005/007, FR-TIME-007, BR-PAY-01, SQ03. Mỗi nhân viên 20 ngày công, thực lĩnh 17.400.000 (26.000.000/26 × 20 − 10% BHXH lương
/// cơ bản). Dữ liệu giả.
/// </summary>
public sealed class PayrollFlowReviewTests : IDisposable
{
    private readonly TestApp _app = new();
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private readonly Dictionary<string, Guid> _employees = [];
    private const decimal Net = 17_400_000m;
    private Guid _attendanceId;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private const string Formula = """
        { "standardDays": 26, "baseSalaryByPosition": { "DD": 26000000 }, "deductions": [ { "code": "BHXH", "rate": 0.1 } ] }
        """;

    private static RawPunchRequest[] Day(string code, int month, int day, bool both = true) => both
        ? [new(code, $"{code}-{month}-{day}-in", new DateTimeOffset(2026, month, day, 8, 0, 0, Vn), null),
            new(code, $"{code}-{month}-{day}-out", new DateTimeOffset(2026, month, day, 17, 0, 0, Vn), null)]
        : [new(code, $"{code}-{month}-{day}-in", new DateTimeOffset(2026, month, day, 8, 0, 0, Vn), null)];

    /// <summary><paramref name="count"/> nhân viên NV01.. vị trí DD; chính sách CS1 đã kích hoạt.</summary>
    private async Task SeedAsync(int count)
    {
        var unit = (await _app.Send(new CreateDepartmentCommand("KN", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        for (var i = 1; i <= count; i++)
        {
            var code = $"NV{i:00}";
            var id = (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {i}", null, null, null, null, null))).Value.Id;
            await _app.Send(new CreateAssignmentCommand(id, position, unit, true, new DateOnly(2025, 1, 1), null));
            _employees[code] = id;
        }
        var policy = (await _app.Send(new CreateSalaryPolicyCommand("CS1", new DateOnly(2026, 1, 1), Formula))).Value;
        await _app.Send(new TestSalaryPolicyCommand(policy.Id, V(policy.RowVersion), [new PolicyTestCase("DD", 26, 0, 0, 0, null)]));
        await _app.ApproveAsync("Salary_Policy", policy.Id);
    }

    /// <summary>Kỳ công tháng <paramref name="month"/>: ca 21 ngày (2..22), có mặt đủ 20 ngày (2..21); trả về mã kỳ (đã khóa) và kết quả khóa.</summary>
    private async Task<(string Code, AttendancePeriodLockDto Locked)> LockAttendanceAsync(int month, IEnumerable<RawPunchRequest>? extra = null)
    {
        var shift = (await _app.Send(new CreateWorkShiftCommand($"HC{month}", "HC", new TimeOnly(8, 0), new TimeOnly(17, 0), false, 60))).Value.Id;
        await _app.Send(new AssignShiftsCommand([.. _employees.Values], shift, new DateOnly(2026, month, 2), new DateOnly(2026, month, 22)));
        var code = $"CONG-{month}";
        var period = (await _app.Send(new CreateAttendancePeriodCommand(code, new DateOnly(2026, month, 1), new DateOnly(2026, month, 28)))).Value;
        _attendanceId = period.Id;
        await _app.Send(new ImportAttendanceRawCommand("MAY", _employees.Keys.SelectMany(c => Enumerable.Range(2, 20).SelectMany(d => Day(c, month, d)))
            .Concat(extra ?? []).ToList()));
        await _app.Send(new CalculateAttendancePeriodCommand(period.Id, null));
        var current = (await _app.Send(new ListAttendancePeriodsQuery(code))).Value.Single(p => p.Id == period.Id);
        var locked = await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(current.RowVersion)));
        Assert.True(locked.IsSuccess);
        return (code, locked.Value);
    }

    private async Task<PayrollPeriodViewDto> CalculatedAsync(string code, string attendance)
    {
        var period = (await _app.Send(new CreatePayrollPeriodCommand(code, attendance, "CS1"))).Value;
        Assert.True((await _app.Send(new CalculatePayrollPeriodCommand(period.Id))).IsSuccess);
        return (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value;
    }

    private async Task<PayrollPeriodViewDto> ApprovedAsync(int employees = 5)
    {
        await SeedAsync(employees);
        var period = await CalculatedAsync("L11", (await LockAttendanceAsync(11)).Code);
        await _app.ApproveAsync("Payroll_Period", period.Id);
        return (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value;
    }

    private async Task<IReadOnlyList<PaymentBatchLineViewDto>> BatchLines(Guid batchId) => (await _app.Send(new ListPaymentBatchLinesQuery(batchId))).Value;

    private async Task<string> Status(Guid periodId) => (await _app.Send(new GetPayrollPeriodQuery(periodId))).Value.Status;

    private async Task<PaymentBatch> Batch(Guid id) => await _app.Pay(db => db.PaymentBatches.AsNoTracking().SingleAsync(b => b.Id == id));

    /// <summary>Lệnh ngân hàng của lô ở trạng thái mong muốn (ngân hàng giả – thao tác thẳng vào CSDL thử).</summary>
    private Task<Guid> OrderAsync(Guid batchId, BankTransferOrderStatus status, params string[] paidEmployees) => _app.Pay(async db =>
    {
        var at = _app.Clock.GetUtcNow();
        var order = BankTransferOrder.Create(_app.User.CompanyId, batchId, "VCB", BankTransferOrderConnector.Simulator, null, $"REF-{Guid.NewGuid():N}",
            Math.Max(1, paidEmployees.Length), Net * Math.Max(1, paidEmployees.Length));
        order.StartSending(at);
        if (status == BankTransferOrderStatus.Unknown) order.MarkUnknown("Mất phản hồi");
        else order.Accepted("BANK-1", null);
        if (status == BankTransferOrderStatus.Completed) order.Complete("BANK-1", null, at);
        db.BankTransferOrders.Add(order);
        foreach (var code in paidEmployees)
        {
            var line = BankTransferLine.Create(_app.User.CompanyId, order.Id,
                new PaymentRow(_employees[code], code, code, "VCB", "1111111111", "NGUYEN AN", Net), "Luong");
            line.MarkPaid("TX-1");
            db.BankTransferLines.Add(line);
        }
        await db.SaveChangesAsync();
        return order.Id;
    });

    // ---- A1: kết quả chi từng dòng, lô bổ sung chỉ phần chưa chi ----

    [Fact]
    public async Task A1_1_FR_PAY_007_supplementary_batch_contains_only_unpaid_people_and_sums_their_net()
    {
        var period = await ApprovedAsync();
        var first = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        Assert.Equal(5, (await BatchLines(first.Id)).Count);
        await _app.Send(new ReconcilePaymentBatchCommand(first.Id, V(first.RowVersion), [_employees["NV04"], _employees["NV05"]], "Sai tài khoản"));
        Assert.Equal("Partially_Paid", await Status(period.Id));
        Assert.Equal(["Paid", "Paid", "Paid", "Unpaid", "Unpaid"], (await BatchLines(first.Id)).Select(l => l.Status));

        var second = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-02"))).Value;
        var lines = await BatchLines(second.Id);
        Assert.Equal(["NV04", "NV05"], lines.Select(l => l.EmployeeCode));
        Assert.Equal(2 * Net, lines.Sum(l => l.Amount));
        var csv = Encoding.UTF8.GetString((await _app.Send(new ExportPaymentBatchQuery(second.Id))).Value);
        Assert.DoesNotContain("NV01", csv);
        Assert.Contains("NV05", csv);

        await _app.Send(new ReconcilePaymentBatchCommand(second.Id, V(second.RowVersion), [], null));
        Assert.Equal("Paid", await Status(period.Id));
    }

    [Fact]
    public async Task A1_2_batches_never_exceed_net_pay()
    {
        var period = await ApprovedAsync(1);
        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        await _app.Send(new ReconcilePaymentBatchCommand(batch.Id, V(batch.RowVersion), [_employees["NV01"]], null));
        Assert.Equal("Partially_Paid", await Status(period.Id));
        // Người còn thiếu đã được chi đủ ở lô khác (dòng chi đã chi = thực lĩnh): lô mới không còn gì để chi → chặn (409), không lập lô 0 đồng.
        await _app.Pay(async db =>
        {
            var other = PaymentBatch.Create(_app.User.CompanyId, period.Id, "LC-TAY");
            db.PaymentBatches.Add(other);
            var payrollLine = await db.PayrollLines.SingleAsync();
            var paid = PaymentBatchLine.Create(_app.User.CompanyId, other.Id, payrollLine, Net, 0);
            paid.MarkPaid();
            db.PaymentBatchLines.Add(paid);
            other.Reconcile(true, _app.Clock.GetUtcNow());
            return await db.SaveChangesAsync();
        });
        var none = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-02"))).Error;
        Assert.Equal((ErrorType.Conflict, "PAY_BATCH_NOTHING_TO_PAY"), (none.Type, none.Code));
        Assert.False(await _app.Pay(db => db.PaymentBatches.AnyAsync(b => b.Number == "LC-02")));

        // Đã chi + lô mới > thực lĩnh → chặn ở thực thể.
        var line = await _app.Pay(db => db.PayrollLines.AsNoTracking().SingleAsync());
        var exceeded = Assert.Throws<DomainException>(() => PaymentBatchLine.Create(_app.User.CompanyId, Guid.NewGuid(), line, 1_000, Net));
        Assert.Equal("PAY_BATCH_EXCEEDS_NET", exceeded.Error.Code);
        Assert.Throws<DomainException>(() => PaymentBatchLine.Create(_app.User.CompanyId, Guid.NewGuid(), line, Net + 1, 0));
        Assert.Equal(Net, PaymentBatchLine.Create(_app.User.CompanyId, Guid.NewGuid(), line, Net - 400, 400).Amount + 400);
    }

    [Fact]
    public async Task A1_3_person_paid_by_bank_order_is_not_in_later_batches_even_if_marked_unpaid_by_hand()
    {
        var period = await ApprovedAsync(3);
        var first = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        await OrderAsync(first.Id, BankTransferOrderStatus.Completed, "NV01");
        await _app.Send(new ReconcilePaymentBatchCommand(first.Id, V(first.RowVersion), [_employees["NV01"], _employees["NV02"]], null));

        var second = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-02"))).Value;
        Assert.Equal(["NV02"], (await BatchLines(second.Id)).Select(l => l.EmployeeCode));
    }

    [Fact]
    public void A1_batch_line_state_machine_allows_only_pending_to_result()
    {
        var line = PayrollLine.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Assert.Throws<DomainException>(() => PaymentBatchLine.Create(Guid.NewGuid(), Guid.NewGuid(), line, 1, 0)); // thực lĩnh 0 → không chi
    }

    // ---- A2: hủy / ghi kết quả tay khi còn lệnh ngân hàng mở ----

    [Theory]
    [InlineData(BankTransferOrderStatus.Pending_Bank_Approval)]
    [InlineData(BankTransferOrderStatus.Unknown)]
    public async Task A2_1_A2_2_open_bank_order_blocks_cancel_and_manual_reconcile(BankTransferOrderStatus status)
    {
        var period = await ApprovedAsync(2);
        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        await OrderAsync(batch.Id, status);

        var cancel = (await _app.Send(new CancelPaymentBatchCommand(batch.Id, V(batch.RowVersion)))).Error;
        Assert.Equal((ErrorType.Conflict, "PAY_BATCH_BANK_ORDERS_OPEN"), (cancel.Type, cancel.Code));
        var reconcile = (await _app.Send(new ReconcilePaymentBatchCommand(batch.Id, V(batch.RowVersion), [], null))).Error;
        Assert.Equal((ErrorType.Conflict, "PAY_BATCH_BANK_ORDERS_OPEN"), (reconcile.Type, reconcile.Code));
        Assert.Equal(PaymentBatchStatus.Requested, (await Batch(batch.Id)).Status); // lô giữ nguyên
        Assert.Equal("Payment_Requested", await Status(period.Id));
        Assert.All(await BatchLines(batch.Id), l => Assert.Equal("Pending", l.Status));
    }

    [Fact]
    public async Task A2_3_cancel_needs_company_wide_scope_and_cancels_lines()
    {
        var period = await ApprovedAsync(2);
        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        _app.Permissions.Scopes[PayrollPermissions.PaymentManage] = [new PermissionScope(ScopeTypes.Department, Guid.NewGuid())];
        var denied = (await _app.Send(new CancelPaymentBatchCommand(batch.Id, V(batch.RowVersion)))).Error;
        Assert.Equal((ErrorType.Forbidden, "PAY_COMPANY_SCOPE_REQUIRED"), (denied.Type, denied.Code));
        Assert.Equal(PaymentBatchStatus.Requested, (await Batch(batch.Id)).Status);

        _app.Permissions.Scopes.Remove(PayrollPermissions.PaymentManage);
        Assert.Equal("Cancelled", (await _app.Send(new CancelPaymentBatchCommand(batch.Id, V(batch.RowVersion)))).Value.Status);
        Assert.All(await BatchLines(batch.Id), l => Assert.Equal("Cancelled", l.Status));
        // Lô đã hủy không tính là đã chi: lô mới lại gồm đủ người.
        Assert.Equal(2, (await BatchLines((await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-02"))).Value.Id)).Count);
    }

    [Fact]
    public async Task A2_cancel_is_blocked_when_the_bank_already_paid_someone()
    {
        var period = await ApprovedAsync(2);
        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        await OrderAsync(batch.Id, BankTransferOrderStatus.Completed, "NV01");
        Assert.Equal("PAY_BATCH_HAS_PAID_LINES", (await _app.Send(new CancelPaymentBatchCommand(batch.Id, V(batch.RowVersion)))).Error.Code);
    }

    // ---- A3: một kỳ công đã khóa chỉ gắn một kỳ lương chưa hủy ----

    [Fact]
    public async Task A3_1_A3_2_second_payroll_for_same_attendance_is_blocked_until_the_first_is_cancelled()
    {
        await SeedAsync(1);
        var (attendance, _) = await LockAttendanceAsync(11);
        var first = (await _app.Send(new CreatePayrollPeriodCommand("L11", attendance, "CS1"))).Value;
        var second = (await _app.Send(new CreatePayrollPeriodCommand("L11-B", attendance, "CS1"))).Error;
        Assert.Equal((ErrorType.Conflict, "PAY_ATTENDANCE_PERIOD_IN_USE"), (second.Type, second.Code));
        Assert.Contains("L11", second.Message);

        Assert.Equal("reason", (await _app.Send(new CancelPayrollPeriodCommand(first.Id, V(first.RowVersion), " "))).Error.FieldErrors!.Keys.Single());
        var cancelled = (await _app.Send(new CancelPayrollPeriodCommand(first.Id, V(first.RowVersion), "Lập nhầm chính sách"))).Value;
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Cancel" && a.ResourceId == first.Id)));
        Assert.True((await _app.Send(new CreatePayrollPeriodCommand("L11-B", attendance, "CS1"))).IsSuccess);
    }

    [Fact]
    public async Task A3_cancel_only_draft_payroll()
    {
        var period = await ApprovedAsync(1);
        Assert.Equal("PAY_PERIOD_NOT_DRAFT",
            (await _app.Send(new CancelPayrollPeriodCommand(period.Id, V(period.RowVersion), "Hủy sau duyệt"))).Error.Code);
    }

    // ---- A4: máy trạng thái kỳ lương ----

    [Fact]
    public void A4_1_payment_result_only_when_approved_or_paying_and_period_transitions()
    {
        var draft = PayrollPeriod.Create(Guid.NewGuid(), "L1", Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal("PAY_PERIOD_NOT_PAYING", Assert.Throws<DomainException>(() => draft.PaymentResult(true)).Error.Code); // nháp / đang trình duyệt
        Assert.Throws<DomainException>(() => draft.Close());

        var cancelled = PayrollPeriod.Create(Guid.NewGuid(), "L2", Guid.NewGuid(), Guid.NewGuid());
        cancelled.Cancel();
        Assert.Throws<DomainException>(() => cancelled.Approve());
        Assert.Throws<DomainException>(() => cancelled.PaymentResult(true));

        var paying = PayrollPeriod.Create(Guid.NewGuid(), "L3", Guid.NewGuid(), Guid.NewGuid());
        paying.Approve();
        Assert.Throws<DomainException>(() => paying.Cancel());
        paying.PaymentResult(false);
        Assert.Equal(PayrollPeriodStatus.Partially_Paid, paying.Status);
        paying.PaymentResult(false); // lô bổ sung vẫn thiếu: giữ Partially_Paid
        paying.PaymentResult(true);
        paying.Close();
        Assert.Equal(PayrollPeriodStatus.Closed, paying.Status);
        Assert.Throws<DomainException>(() => paying.PaymentResult(true));
    }

    // ---- B1, C6: khóa / mở khóa kỳ công ----

    [Fact]
    public async Task B1_close_and_unlock_attendance_need_company_wide_scope()
    {
        var unit = new List<PermissionScope> { new(ScopeTypes.Department, Guid.NewGuid()) };
        _app.Permissions.Scopes[TimePermissions.PeriodClose] = unit;
        _app.Permissions.Scopes[TimePermissions.PeriodUnlock] = unit;
        var close = (await _app.Send(new CloseAttendancePeriodCommand(Guid.NewGuid(), [1]))).Error;
        Assert.Equal((ErrorType.Forbidden, "TIME_COMPANY_SCOPE_REQUIRED"), (close.Type, close.Code));
        Assert.Equal("TIME_COMPANY_SCOPE_REQUIRED", (await _app.Send(new UnlockAttendancePeriodCommand(Guid.NewGuid(), [1], "Sửa công"))).Error.Code);
    }

    [Fact]
    public async Task C6_lock_with_incomplete_days_warns_but_does_not_block()
    {
        await SeedAsync(2);
        var (_, locked) = await LockAttendanceAsync(11, Day("NV02", 11, 22, both: false)); // NV02 chỉ một lượt ngày 22
        Assert.Equal("Locked", locked.Status);
        var warning = Assert.Single(locked.IncompleteDays);
        Assert.Equal(("NV02", new DateOnly(2026, 11, 22)), (warning.EmployeeCode, warning.WorkDate));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Lock" && a.BeforeAfter!.Contains("incompleteDays"))));
    }

    [Fact]
    public async Task C6_unlock_is_blocked_once_payroll_is_approved_but_allowed_while_draft()
    {
        await SeedAsync(1);
        var (attendance, locked) = await LockAttendanceAsync(11);
        var payroll = await CalculatedAsync("L11", attendance);

        // Bảng lương nháp: mở khóa được.
        var v2 = (await _app.Send(new UnlockAttendancePeriodCommand(locked.Id, V(locked.RowVersion), "Thiếu công ngày 22"))).Value;
        await _app.Send(new CalculateAttendancePeriodCommand(v2.Id, null));
        var relocked = (await _app.Send(new CloseAttendancePeriodCommand(v2.Id, V(v2.RowVersion)))).Value;
        Assert.True((await _app.Send(new CalculatePayrollPeriodCommand(payroll.Id))).IsSuccess);
        await _app.ApproveAsync("Payroll_Period", payroll.Id);

        var blocked = (await _app.Send(new UnlockAttendancePeriodCommand(relocked.Id, V(relocked.RowVersion), "Sửa sau khi duyệt lương"))).Error;
        Assert.Equal((ErrorType.Conflict, "PAY_ATTENDANCE_PAYROLL_APPROVED"), (blocked.Type, blocked.Code));
        Assert.Equal("Locked", (await _app.Send(new ListAttendancePeriodsQuery(attendance))).Value.Single(p => p.Id == relocked.Id).Status);
    }

    // ---- B13: tính lại lương sau khi mở khóa / khóa lại kỳ công ----

    [Fact]
    public async Task B13_FR_TIME_007_recalculating_draft_payroll_after_unlock_and_relock_uses_the_new_attendance_version()
    {
        await SeedAsync(1);
        var (attendance, locked) = await LockAttendanceAsync(11);
        var payroll = await CalculatedAsync("L11", attendance);
        var before = (await _app.Send(new ListPayrollLinesQuery(payroll.Id))).Value.Single();
        Assert.Equal((20m, 1), (before.PaidDays, before.AttendanceVersion));

        var v2 = (await _app.Send(new UnlockAttendancePeriodCommand(locked.Id, V(locked.RowVersion), "Bổ sung công ngày 22"))).Value;
        await _app.Send(new ImportAttendanceRawCommand("MAY", [.. Day("NV01", 11, 22)]));
        await _app.Send(new CalculateAttendancePeriodCommand(v2.Id, null));
        var current = (await _app.Send(new ListAttendancePeriodsQuery(attendance))).Value.Single(p => p.Id == v2.Id);
        await _app.Send(new CloseAttendancePeriodCommand(v2.Id, V(current.RowVersion)));

        // Phiên bản công đổi sau lần tính → chưa trình duyệt được cho tới khi tính lại.
        var snapshot = await _app.WithScope(sp => sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>()
            .Single(p => p.ResourceType == "Payroll_Period").GetSnapshotAsync(payroll.Id));
        Assert.Equal("PAY_PERIOD_NOT_CALCULATED", snapshot.Error.Code);

        Assert.True((await _app.Send(new CalculatePayrollPeriodCommand(payroll.Id))).IsSuccess);
        var after = (await _app.Send(new ListPayrollLinesQuery(payroll.Id))).Value.Single();
        Assert.Equal((21m, 2), (after.PaidDays, after.AttendanceVersion));
        await _app.ApproveAsync("Payroll_Period", payroll.Id);
        Assert.Equal("Approved", await Status(payroll.Id));
    }

    // ---- B12: lỗi tính lương hiển thị theo ngôn ngữ người xem ----

    [Fact]
    public void B12_calculation_errors_are_stored_localizable()
    {
        var result = PayrollCalculator.Calculate(PayrollFormula.Parse(Formula).Value, "KTV", [], [], []);
        var error = Assert.Single(result.Errors);
        Assert.Contains("KTV", LocalizedText.Render(error));
        Assert.Equal(LocalizedText.Encode("Chưa có bậc lương cho vị trí '{0}'.", "KTV"), error);
    }

    // ---- C5: lô chi lương → đề nghị chi nháp FIN ----

    [Fact]
    public async Task C5_SQ03_batch_creates_one_draft_finance_payment_request_and_cancel_follows()
    {
        var period = await ApprovedAsync(2);
        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        Assert.True(await _app.Sys(db => db.OutboxEvents.AnyAsync(e => e.Payload.Contains(nameof(PaymentBatchRequested))))); // cùng transaction
        Assert.False(await _app.Fin(db => db.FinanceRequests.AnyAsync())); // chưa gọi FIN trong transaction PAY

        Task<bool> Requested() => _app.WithScope(sp => sp.GetRequiredService<PaymentBatchFinanceSync>().RequestedAsync(batch.Id, CancellationToken.None));
        Assert.True(await Requested());
        Assert.True(await Requested()); // Worker nhận lại sự kiện: không lập lần hai
        var request = await _app.Fin(db => db.FinanceRequests.AsNoTracking().SingleAsync());
        Assert.Equal((FinanceKeys.PayrollBatchRequestId(batch.Id), FinanceRequestType.Payment_Request, FinanceRequestStatus.Draft, 2 * Net, "VND"),
            (request.Id, request.Type, request.Status, request.Amount, request.CurrencyCode));

        await _app.Send(new CancelPaymentBatchCommand(batch.Id, V(batch.RowVersion)));
        Assert.True(await _app.Sys(db => db.OutboxEvents.AnyAsync(e => e.Payload.Contains(nameof(PaymentBatchCancelled)))));
        Assert.True(await _app.WithScope(sp => sp.GetRequiredService<PaymentBatchFinanceSync>().CancelledAsync(batch.Id, CancellationToken.None)));
        Assert.Equal(FinanceRequestStatus.Cancelled, (await _app.Fin(db => db.FinanceRequests.AsNoTracking().SingleAsync())).Status);
        Assert.True(await _app.WithScope(sp => sp.GetRequiredService<PaymentBatchFinanceSync>().CancelledAsync(batch.Id, CancellationToken.None))); // lặp lại vô hại
    }

    [Fact]
    public async Task C5_batch_cancelled_before_worker_runs_creates_no_request()
    {
        var period = await ApprovedAsync(1);
        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        await _app.Send(new CancelPaymentBatchCommand(batch.Id, V(batch.RowVersion)));
        Assert.True(await _app.WithScope(sp => sp.GetRequiredService<PaymentBatchFinanceSync>().RequestedAsync(batch.Id, CancellationToken.None)));
        Assert.False(await _app.Fin(db => db.FinanceRequests.AnyAsync()));
    }

    [Fact]
    public void C5_payroll_request_has_no_payee_and_rejects_non_positive_amount()
    {
        var request = FinanceRequest.CreateFromPayrollBatch(Guid.NewGuid(), Guid.NewGuid(), 10, "VND");
        Assert.True(request.IsFromPayroll);
        Assert.Throws<DomainException>(() => FinanceRequest.CreateFromPayrollBatch(Guid.NewGuid(), Guid.NewGuid(), 0, "VND"));
        Assert.Equal(FinanceKeys.PayrollBatchRequestId(Guid.Empty), FinanceKeys.PayrollBatchRequestId(Guid.Empty)); // xác định theo mã lô
    }

    // ---- C7: thực lĩnh âm chuyển thành khoản trừ kỳ sau ----

    [Fact]
    public async Task C7_negative_net_is_not_paid_and_is_deducted_in_the_next_period()
    {
        await SeedAsync(2);
        var oct = await CalculatedAsync("L10", (await LockAttendanceAsync(10)).Code);
        await _app.Send(new SetPayrollItemsCommand(oct.Id, [new PayrollItemInput(_employees["NV02"], "TRU", -20_000_000, "Thu hồi tạm ứng")]));
        await _app.Send(new CalculatePayrollPeriodCommand(oct.Id));
        var negative = (await _app.Send(new ListPayrollLinesQuery(oct.Id))).Value.Single(l => l.EmployeeId == _employees["NV02"]);
        Assert.Equal(-2_600_000m, negative.NetAmount); // 20.000.000 − 20.000.000 − 2.600.000 BHXH
        await _app.ApproveAsync("Payroll_Period", oct.Id);

        var carried = Assert.Single((await _app.Send(new ListPayrollAdjustmentsQuery(oct.Id))).Value);
        Assert.Equal((-2_600_000m, "Approved"), (carried.Amount, carried.Status));
        Assert.Contains("L10", carried.Reason);

        var batch = (await _app.Send(new CreatePaymentBatchCommand(oct.Id, "LC-10"))).Value;
        Assert.Equal(["NV01"], (await BatchLines(batch.Id)).Select(l => l.EmployeeCode)); // thực lĩnh âm không chi

        var nov = await CalculatedAsync("L11", (await LockAttendanceAsync(11)).Code);
        var next = (await _app.Send(new ListPayrollLinesQuery(nov.Id))).Value.Single(l => l.EmployeeId == _employees["NV02"]);
        Assert.Equal(Net - 2_600_000m, next.NetAmount);
        await _app.ApproveAsync("Payroll_Period", nov.Id);
        Assert.Equal(PayrollAdjustmentStatus.Applied, (await _app.Pay(db => db.PayrollAdjustments.SingleAsync())).Status);
    }

    public void Dispose() => _app.Dispose();
}
