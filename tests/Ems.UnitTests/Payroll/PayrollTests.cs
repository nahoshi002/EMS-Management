using System.Text;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Payroll.Application;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Application.Policies;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Payroll;

/// <summary>PAY FR-PAY-001..008, BR-PAY-01 qua pipeline thật, dùng công đã khóa thật của TIME. Lương cơ bản 26.000.000 / 26 ngày = 1.000.000/ngày.</summary>
public sealed class PayrollTests : IDisposable
{
    private readonly TestApp _app = new();
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private Guid _employee, _unit;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private static DateTimeOffset T(int month, int day, int hour) => new(2026, month, day, hour, 0, 0, Vn);

    private const string Formula = """
        { "standardDays": 26, "baseSalaryByPosition": { "DD": 26000000 }, "deductions": [ { "code": "BHXH", "rate": 0.1 } ] }
        """;

    /// <summary>Khoa Nội, vị trí DD, NV01 phân công chính; kỳ công tháng <paramref name="month"/> có <paramref name="presentDays"/> ngày có mặt, đã khóa.</summary>
    private async Task SeedAsync()
    {
        _unit = (await _app.Send(new CreateDepartmentCommand("KN", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        var position = (await _app.Send(new CreatePositionCommand(_unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn An", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_employee, position, _unit, true, new DateOnly(2025, 1, 1), null));
    }

    private async Task<string> LockAttendanceAsync(int month, int presentDays)
    {
        var shift = (await _app.Send(new CreateWorkShiftCommand($"HC{month}", "HC", new TimeOnly(8, 0), new TimeOnly(17, 0), false, 60))).Value.Id;
        await _app.Send(new AssignShiftsCommand([_employee], shift, new DateOnly(2026, month, 2), new DateOnly(2026, month, 2 + presentDays)));
        var code = $"CONG-{month}";
        var period = (await _app.Send(new CreateAttendancePeriodCommand(code, new DateOnly(2026, month, 1), new DateOnly(2026, month, 28)))).Value;
        await _app.Send(new ImportAttendanceRawCommand("MAY", Enumerable.Range(2, presentDays)
            .SelectMany(d => new[] { new RawPunchRequest("NV01", $"{month}-{d}-in", T(month, d, 8), null), new RawPunchRequest("NV01", $"{month}-{d}-out", T(month, d, 17), null) })
            .ToList()));
        await _app.Send(new CalculateAttendancePeriodCommand(period.Id, null));
        var current = (await _app.Send(new ListAttendancePeriodsQuery(code))).Value.Single();
        Assert.True((await _app.Send(new CloseAttendancePeriodCommand(period.Id, V(current.RowVersion)))).IsSuccess);
        return code;
    }

    private async Task<SalaryPolicyDto> ActivePolicyAsync(string json = Formula, DateOnly? from = null)
    {
        var policy = (await _app.Send(new CreateSalaryPolicyCommand("CS1", from ?? new DateOnly(2026, 1, 1), json))).Value;
        var tested = (await _app.Send(new TestSalaryPolicyCommand(policy.Id, V(policy.RowVersion), [new PolicyTestCase("DD", 26, 0, 0, 0, null)]))).Value;
        Assert.True(tested.Passed);
        await _app.ApproveAsync("Salary_Policy", policy.Id);
        return (await _app.Send(new ListSalaryPoliciesQuery("CS1"))).Value.Single(p => p.Id == policy.Id);
    }

    private async Task<PayrollPeriodViewDto> CalculatedPeriodAsync(string code, string attendanceCode)
    {
        var period = (await _app.Send(new CreatePayrollPeriodCommand(code, attendanceCode, "CS1"))).Value;
        Assert.True((await _app.Send(new CalculatePayrollPeriodCommand(period.Id))).IsSuccess);
        return (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value;
    }

    private async Task<PayrollLineDetailDto> Line(Guid period) => (await _app.Send(new ListPayrollLinesQuery(period))).Value.Single();

    // ---- Chính sách ----

    [Fact]
    public async Task FR_PAY_002_policy_must_pass_test_run_before_activation_and_edit_resets_it()
    {
        var policy = (await _app.Send(new CreateSalaryPolicyCommand("CS1", new DateOnly(2026, 1, 1), Formula))).Value;
        var provider = () => _app.WithScope(sp => sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>()
            .Single(p => p.ResourceType == "Salary_Policy").GetSnapshotAsync(policy.Id));
        Assert.Equal("PAY_POLICY_NOT_TESTED", (await provider()).Error.Code);

        var failed = (await _app.Send(new TestSalaryPolicyCommand(policy.Id, V(policy.RowVersion), [new PolicyTestCase("KTV", 26, 0, 0, 0, null)]))).Value;
        Assert.False(failed.Passed);
        Assert.Equal("Draft", failed.Policy.Status);

        var passed = (await _app.Send(new TestSalaryPolicyCommand(policy.Id, V(failed.Policy.RowVersion), [new PolicyTestCase("DD", 25, 1, 0, 60, null)]))).Value;
        Assert.Equal(("Tested", 26_187_500m), (passed.Policy.Status, passed.Cases.Single().Gross)); // 26 ngày + 1 giờ làm thêm × 125.000 × 1,5
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Test_Run")));

        var edited = (await _app.Send(new UpdateSalaryPolicyCommand(policy.Id, V(passed.Policy.RowVersion), new DateOnly(2026, 1, 1), Formula))).Value;
        Assert.Equal("Draft", edited.Status);
    }

    /// <summary>Hồi quy 2026-11-12: duyệt phiên bản không theo thứ tự ngày hiệu lực không được kết thúc phiên bản sau trước ngày bắt đầu của nó.</summary>
    /// <summary>Chốt 2026-11-12: lô chi trả và tính kỳ (thu nhập toàn công ty) cần quyền phạm vi Company.</summary>
    [Fact]
    public async Task FR_PAY_007_payment_batches_and_calculation_need_company_wide_scope()
    {
        var unit = new List<Ems.BuildingBlocks.Application.Security.PermissionScope>
            { new(Ems.BuildingBlocks.Application.Security.ScopeTypes.Department, Guid.NewGuid()) };
        _app.Permissions.Scopes[PayrollPermissions.PaymentManage] = unit;
        _app.Permissions.Scopes[PayrollPermissions.PeriodManage] = unit;
        Assert.Equal("PAY_COMPANY_SCOPE_REQUIRED", (await _app.Send(new ListPaymentBatchesQuery(Guid.NewGuid()))).Error.Code);
        Assert.Equal("PAY_COMPANY_SCOPE_REQUIRED", (await _app.Send(new CreatePaymentBatchCommand(Guid.NewGuid(), "LO-1"))).Error.Code);
        Assert.Equal("PAY_COMPANY_SCOPE_REQUIRED", (await _app.Send(new CalculatePayrollPeriodCommand(Guid.NewGuid()))).Error.Code);
    }

    [Fact]
    public async Task FR_PAY_002_versions_approved_out_of_order_keep_a_continuous_timeline()
    {
        var v1 = await ActivePolicyAsync();
        async Task<Guid> Tested(DateOnly from)
        {
            var draft = (await _app.Send(new CreateSalaryPolicyCommand("CS1", from, Formula))).Value;
            return (await _app.Send(new TestSalaryPolicyCommand(draft.Id, V(draft.RowVersion), [new PolicyTestCase("DD", 26, 0, 0, 0, null)]))).Value.Policy.Id;
        }
        var v2 = await Tested(new DateOnly(2027, 2, 1));
        var v3 = await Tested(new DateOnly(2027, 3, 1));
        await _app.ApproveAsync("Salary_Policy", v3); // duyệt bản sau trước
        await _app.ApproveAsync("Salary_Policy", v2);

        var all = (await _app.Send(new ListSalaryPoliciesQuery("CS1"))).Value;
        Assert.Equal(new DateOnly(2027, 2, 1), all.Single(p => p.Id == v1.Id).EffectiveTo);
        Assert.Equal(new DateOnly(2027, 3, 1), all.Single(p => p.Id == v2).EffectiveTo); // v2 kết thúc khi v3 bắt đầu
        Assert.Null(all.Single(p => p.Id == v3).EffectiveTo); // v3 không bị cắt trước ngày bắt đầu
    }

    [Fact]
    public async Task FR_PAY_001_new_version_is_not_retroactive()
    {
        var v1 = await ActivePolicyAsync();
        Assert.Equal("PAY_POLICY_VERSION_ORDER", (await _app.Send(new CreateSalaryPolicyCommand("CS1", new DateOnly(2025, 12, 1), Formula))).Error.Code);
        var v2 = (await _app.Send(new CreateSalaryPolicyCommand("CS1", new DateOnly(2026, 12, 1), Formula))).Value;
        var tested = (await _app.Send(new TestSalaryPolicyCommand(v2.Id, V(v2.RowVersion), [new PolicyTestCase("DD", 26, 0, 0, 0, null)]))).Value;
        await _app.ApproveAsync("Salary_Policy", tested.Policy.Id);

        var all = (await _app.Send(new ListSalaryPoliciesQuery("CS1"))).Value;
        Assert.Equal(new DateOnly(2026, 12, 1), all.Single(p => p.Id == v1.Id).EffectiveTo);
        Assert.Equal(("Active", 2), (all.Single(p => p.Id == v2.Id).Status, all.Single(p => p.Id == v2.Id).VersionNumber));
    }

    // ---- Kỳ lương ----

    [Fact]
    public async Task FR_PAY_003_calculation_uses_locked_attendance_and_keeps_inputs_and_versions()
    {
        await SeedAsync();
        await ActivePolicyAsync();
        Assert.Equal("PAY_ATTENDANCE_NOT_LOCKED", (await _app.Send(new CreatePayrollPeriodCommand("L11", "CONG-CHUA-CO", "CS1"))).Error.Code);
        var attendance = await LockAttendanceAsync(11, 20);
        var period = await CalculatedPeriodAsync("L11", attendance);
        await _app.Send(new SetPayrollItemsCommand(period.Id, [new PayrollItemInput(_employee, "thuong", 500_000, "Thưởng tháng")]));
        await _app.Send(new CalculatePayrollPeriodCommand(period.Id));

        var line = await Line(period.Id);
        Assert.Equal((20m, 20_000_000m + 500_000m, 2_600_000m), (line.PaidDays, line.GrossAmount, line.DeductionAmount));
        Assert.Equal(("DD", attendance, 1, "CS1", 1), (line.PositionCode, line.AttendancePeriodCode, line.AttendanceVersion, line.SalaryPolicyCode, line.SalaryPolicyVersion));
        Assert.Contains(line.Components, c => c.Code == "THUONG");
        var snapshot = await _app.Pay(db => db.PayrollLines.SingleAsync());
        Assert.Contains("formulaHash", snapshot.InputSnapshot);
        Assert.Equal(21, LineSnapshot.FromJson(snapshot.InputSnapshot).Days.Count); // 20 ngày có mặt + 1 ngày có ca nhưng vắng
    }

    [Fact]
    public async Task FR_PAY_004_BR_PAY_01_review_submit_approval_and_approved_table_is_immutable()
    {
        await SeedAsync();
        await ActivePolicyAsync();
        var oct = await CalculatedPeriodAsync("L10", await LockAttendanceAsync(10, 20));
        await _app.ApproveAsync("Payroll_Period", oct.Id);

        var nov = await CalculatedPeriodAsync("L11", await LockAttendanceAsync(11, 10));
        var review = (await _app.Send(new ReviewPayrollPeriodQuery(nov.Id))).Value;
        Assert.Equal("L10", review.PreviousPeriodCode);
        Assert.Contains("CHANGE_OVER_THRESHOLD", review.Rows.Single().Flags); // 10 ngày so với 20 ngày

        await _app.Send(new SetPayrollItemsCommand(nov.Id, [new PayrollItemInput(_employee, "THUONG", 1, null)]));
        var snapshot = await _app.WithScope(sp => sp.GetServices<Ems.BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>()
            .Single(p => p.ResourceType == "Payroll_Period").GetSnapshotAsync(nov.Id));
        Assert.Equal("PAY_PERIOD_NOT_CALCULATED", snapshot.Error.Code); // đầu vào đổi sau lần tính

        Assert.Equal("Approved", (await _app.Send(new GetPayrollPeriodQuery(oct.Id))).Value.Status);
        Assert.Equal("PAY_PERIOD_NOT_DRAFT", (await _app.Send(new CalculatePayrollPeriodCommand(oct.Id))).Error.Code);
        Assert.Equal("PAY_PERIOD_NOT_DRAFT", (await _app.Send(new SetPayrollItemsCommand(oct.Id, [new PayrollItemInput(_employee, "X", 1, null)]))).Error.Code);
    }

    [Fact]
    public async Task FR_PAY_005_adjustment_links_original_line_and_is_accounted_in_next_period()
    {
        await SeedAsync();
        await ActivePolicyAsync();
        var oct = await CalculatedPeriodAsync("L10", await LockAttendanceAsync(10, 20));
        var octLine = await Line(oct.Id);
        Assert.Equal("PAY_PERIOD_NOT_APPROVED", (await _app.Send(new CreatePayrollAdjustmentCommand(octLine.Id, 300_000, "Truy lĩnh"))).Error.Code);
        await _app.ApproveAsync("Payroll_Period", oct.Id);

        var adjustment = (await _app.Send(new CreatePayrollAdjustmentCommand(octLine.Id, 300_000, "Truy lĩnh phụ cấp tháng 10"))).Value;
        await _app.ApproveAsync("Payroll_Adjustment", adjustment.Id);
        Assert.Equal(octLine.NetAmount, (await Line(oct.Id)).NetAmount); // bảng gốc giữ nguyên

        var nov = await CalculatedPeriodAsync("L11", await LockAttendanceAsync(11, 20));
        var novLine = await Line(nov.Id);
        Assert.Contains(novLine.Components, c => c.Code == $"ADJ:{adjustment.Id:N}" && c.Amount == 300_000);
        Assert.Equal(octLine.GrossAmount + 300_000, novLine.GrossAmount);

        await _app.ApproveAsync("Payroll_Period", nov.Id);
        Assert.Equal(PayrollAdjustmentStatus.Applied, (await _app.Pay(db => db.PayrollAdjustments.SingleAsync())).Status);
    }

    [Fact]
    public async Task FR_PAY_007_payment_requested_partial_paid_and_close()
    {
        await SeedAsync();
        await ActivePolicyAsync();
        var period = await CalculatedPeriodAsync("L11", await LockAttendanceAsync(11, 20));
        Assert.Equal("PAY_PERIOD_NOT_APPROVED", (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Error.Code);
        await _app.ApproveAsync("Payroll_Period", period.Id);

        var batch = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-01"))).Value;
        Assert.Equal("Payment_Requested", (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value.Status);
        Assert.Equal("PAY_BATCH_OPEN", (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-02"))).Error.Code);
        var csv = Encoding.UTF8.GetString((await _app.Send(new ExportPaymentBatchQuery(batch.Id))).Value);
        Assert.Contains("NV01", csv);
        Assert.Contains("17400000", csv); // 20 ngày − 10% BHXH trên lương cơ bản 26.000.000

        await _app.Send(new ReconcilePaymentBatchCommand(batch.Id, V(batch.RowVersion), [_employee], "Sai số tài khoản"));
        var partial = (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value;
        Assert.Equal("Partially_Paid", partial.Status);
        Assert.Equal("PAY_PERIOD_NOT_PAID", (await _app.Send(new ClosePayrollPeriodCommand(period.Id, V(partial.RowVersion)))).Error.Code);

        var extra = (await _app.Send(new CreatePaymentBatchCommand(period.Id, "LC-02"))).Value;
        await _app.Send(new ReconcilePaymentBatchCommand(extra.Id, V(extra.RowVersion), [], null));
        var paid = (await _app.Send(new GetPayrollPeriodQuery(period.Id))).Value;
        Assert.Equal("Paid", paid.Status);
        Assert.Equal("Closed", (await _app.Send(new ClosePayrollPeriodCommand(period.Id, V(paid.RowVersion)))).Value.Status);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Reconcile" && a.BeforeAfter!.Contains("Sai số"))));
    }

    [Fact]
    public async Task FR_PAY_006_employee_sees_only_own_approved_payslip_and_access_is_audited()
    {
        await SeedAsync();
        await ActivePolicyAsync();
        var period = await CalculatedPeriodAsync("L11", await LockAttendanceAsync(11, 20));
        var user = await _app.Sec(async db =>
        {
            var u = User.Create(_app.User.CompanyId, "nv01", UserType.Employee, _employee, null);
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });
        _app.User.UserId = user;

        Assert.Empty((await _app.Send(new GetMyPayslipsQuery())).Value); // kỳ nháp chưa hiện
        await _app.ApproveAsync("Payroll_Period", period.Id);
        var slip = Assert.Single((await _app.Send(new GetMyPayslipsQuery())).Value);
        Assert.Equal(("L11", 17_400_000m), (slip.PeriodCode, slip.Line.NetAmount));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Payslip")));

        _app.User.UserId = Guid.NewGuid(); // tài khoản không gắn nhân viên
        Assert.Empty((await _app.Send(new GetMyPayslipsQuery())).Value);
    }

    [Fact]
    public async Task FR_PAY_008_UAT_X_019_report_by_unit_and_salary_needs_payroll_permission()
    {
        await SeedAsync();
        await ActivePolicyAsync();
        var period = await CalculatedPeriodAsync("L11", await LockAttendanceAsync(11, 20));

        var report = (await _app.Send(new GetPayrollReportQuery(period.Id, false))).Value;
        var unit = Assert.Single(report.Departments);
        Assert.Equal(("KN", 1, report.Net), (unit.DepartmentCode, unit.Employees, unit.Net));
        Assert.Contains("KN", Encoding.UTF8.GetString(PayrollReportCsv.Write(report)));

        _app.Permissions.Denied.Add(PayrollPermissions.LineRead);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ListPayrollLinesQuery(period.Id))).Error.Type);
    }

    public void Dispose() => _app.Dispose();
}
