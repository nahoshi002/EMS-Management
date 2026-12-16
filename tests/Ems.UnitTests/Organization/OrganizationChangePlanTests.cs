using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Organization.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Organization;

/// <summary>
/// C4 (rà soát 2026-12-11, chốt 2026-12-12; AC11 mở rộng): đổi cấp trên, đổi tên, ngừng đơn vị đã thành lập đi qua phương án thay đổi
/// có duyệt và ngày hiệu lực, giữ giá trị cũ làm lịch sử; ngừng đơn vị còn nhân sự bị chặn. Đồng hồ: 10/11/2026.
/// </summary>
public sealed class OrganizationChangePlanTests : IDisposable
{
    private readonly TestApp _app = new();
    private static readonly DateOnly Today = new(2026, 11, 10);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task<Guid> ActiveUnit(string code, Guid? parent = null)
    {
        var id = (await _app.Send(new CreateDepartmentCommand(code, $"Đơn vị {code}", null, parent, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", id);
        return id;
    }

    private Task<Result<OrganizationChangePlanViewDto>> Plan(Guid unit, OrganizationChangePlanType type, Guid? parent = null, string? name = null,
        DateOnly? effective = null) =>
        _app.Send(new CreateOrganizationChangePlanCommand(unit, type, parent, name, effective ?? Today.AddDays(3), "Sắp xếp lại khối"));

    private Task<int> RunDue() => _app.WithScope(sp => sp.GetRequiredService<OrganizationChangeService>().RunAsync(CancellationToken.None));

    private Task<Ems.Modules.Organization.Contracts.DepartmentDto> Unit(Guid id) =>
        _app.Send(new GetDepartmentQuery(id)).ContinueWith(t => t.Result.Value);

    [Fact]
    public async Task C4_direct_rename_reparent_or_deactivate_of_an_active_unit_needs_a_change_plan_but_draft_stays_editable()
    {
        var top = await ActiveUnit("K1");
        var unit = await ActiveUnit("K2");
        var current = await Unit(unit);
        Assert.Equal("ORG_CHANGE_PLAN_REQUIRED", (await _app.Send(new UpdateDepartmentCommand(unit, V(current.RowVersion), current.Code, "Tên mới", null, null,
            current.EffectiveFrom, null, null))).Error.Code);
        Assert.Equal("ORG_CHANGE_PLAN_REQUIRED", (await _app.Send(new UpdateDepartmentCommand(unit, V(current.RowVersion), current.Code, current.Name, null, top,
            current.EffectiveFrom, null, null))).Error.Code);
        Assert.Equal("ORG_CHANGE_PLAN_REQUIRED", (await _app.Send(new ChangeDepartmentStatusCommand(unit, V(current.RowVersion), OrganizationStatus.Inactive)))
            .Error.Code);

        // Đơn vị nháp (phương án thành lập chưa duyệt) vẫn sửa trực tiếp như trước.
        var draft = (await _app.Send(new CreateDepartmentCommand("K3", "Nháp", null, null, new DateOnly(2020, 1, 1), null, null))).Value;
        Assert.Equal("Nháp 2", (await _app.Send(new UpdateDepartmentCommand(draft.Id, V(draft.RowVersion), "K3", "Nháp 2", null, top, draft.EffectiveFrom,
            null, null))).Value.Name);
    }

    [Fact]
    public async Task C4_plan_validation_rejects_no_change_cycles_past_dates_and_second_open_plan()
    {
        var top = await ActiveUnit("K1");
        var child = await ActiveUnit("K2", top);
        Assert.Equal(ErrorType.Validation, (await Plan(child, OrganizationChangePlanType.Rename, name: " ")).Error.Type);
        Assert.Equal(ErrorType.Validation, (await Plan(child, OrganizationChangePlanType.Rename, name: "Đơn vị K2")).Error.Type);
        Assert.Equal(ErrorType.Validation, (await Plan(child, OrganizationChangePlanType.Reparent, parent: top)).Error.Type);
        Assert.Equal("ORG_DEPARTMENT_CYCLE", (await Plan(top, OrganizationChangePlanType.Reparent, parent: child)).Error.Code);
        Assert.Equal(ErrorType.Validation, (await Plan(child, OrganizationChangePlanType.Rename, name: "Mới", effective: Today.AddDays(-1))).Error.Type);

        var draftUnit = (await _app.Send(new CreateDepartmentCommand("K9", "Nháp", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        Assert.Equal("ORG_CHANGE_PLAN_DEPARTMENT_NOT_ACTIVE", (await Plan(draftUnit, OrganizationChangePlanType.Rename, name: "Mới")).Error.Code);

        Assert.True((await Plan(child, OrganizationChangePlanType.Rename, name: "Mới")).IsSuccess);
        Assert.Equal("ORG_CHANGE_PLAN_OPEN", (await Plan(child, OrganizationChangePlanType.Reparent, parent: null)).Error.Code);
    }

    [Fact]
    public async Task C4_deactivating_a_unit_with_active_staff_is_blocked_when_planned_and_again_when_applied()
    {
        var unit = await ActiveUnit("K1");
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn Văn A", null, null, null, null, null))).Value.Id;
        var assignment = (await _app.Send(new CreateAssignmentCommand(employee, position, unit, true, new DateOnly(2025, 1, 1), null))).Value;
        await _app.ApproveAsync("Employee", employee);
        Assert.Equal("ORG_DEPARTMENT_HAS_STAFF", (await Plan(unit, OrganizationChangePlanType.Deactivate)).Error.Code);

        // Lập khi đơn vị trống, sau đó có người được phân công lại → tới ngày hiệu lực không áp dụng được (Failed, giữ lý do).
        var empty = await ActiveUnit("K2");
        var plan = (await Plan(empty, OrganizationChangePlanType.Deactivate)).Value;
        await _app.ApproveAsync("Organization_Change_Plan", plan.Plan.Id);
        var emptyPosition = (await _app.Send(new CreatePositionCommand(empty, "BS", "Bác sĩ", 5, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(employee, emptyPosition, empty, false, Today, null));
        _app.Clock.Now = _app.Clock.Now.AddDays(3);
        Assert.Equal(1, await RunDue());
        var failed = Assert.Single((await _app.Send(new ListOrganizationChangePlansQuery(empty, null))).Value).Plan;
        Assert.Equal("Failed", failed.Status);
        Assert.False(string.IsNullOrWhiteSpace(failed.Note));
        Assert.Equal("Active", (await Unit(empty)).Status);
        Assert.NotEqual(Guid.Empty, assignment.Id);
    }

    [Fact]
    public async Task C4_approved_plan_waits_for_effective_date_then_applies_once_and_keeps_old_values()
    {
        var top = await ActiveUnit("K1");
        var unit = await ActiveUnit("K2");
        var rename = (await Plan(unit, OrganizationChangePlanType.Rename, name: "Khoa Hồi sức")).Value;
        Assert.Equal("Draft", rename.Plan.Status);
        await _app.ApproveAsync("Organization_Change_Plan", rename.Plan.Id);
        Assert.Equal("Approved", (await _app.Send(new ListOrganizationChangePlansQuery(unit, null))).Value.Single().Plan.Status);
        Assert.Equal(0, await RunDue()); // chưa tới ngày hiệu lực
        Assert.Equal("Đơn vị K2", (await Unit(unit)).Name);

        _app.Clock.Now = _app.Clock.Now.AddDays(3);
        Assert.Equal(1, await RunDue());
        Assert.Equal(0, await RunDue()); // chạy lại không lặp
        var applied = (await _app.Send(new ListOrganizationChangePlansQuery(unit, null))).Value.Single().Plan;
        Assert.Equal(("Applied", "Đơn vị K2", "Khoa Hồi sức"), (applied.Status, applied.OldName, (await Unit(unit)).Name));
        Assert.NotNull(applied.AppliedAt);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Department" && a.Action == "Apply_Change_Plan")));

        // Đổi cấp trên có hiệu lực ngay hôm nay: áp dụng ngay khi duyệt, lưu cấp trên cũ (trống).
        var move = (await Plan(unit, OrganizationChangePlanType.Reparent, parent: top, effective: EmsToday())).Value;
        await _app.ApproveAsync("Organization_Change_Plan", move.Plan.Id);
        var moved = (await _app.Send(new ListOrganizationChangePlansQuery(unit, OrganizationChangePlanStatus.Applied))).Value
            .Single(p => p.Plan.Id == move.Plan.Id).Plan;
        Assert.Null(moved.OldParentDepartmentId);
        Assert.Equal(top, (await Unit(unit)).ParentDepartmentId);
    }

    private DateOnly EmsToday() => DateOnly.FromDateTime(_app.Clock.Now.ToOffset(TimeSpan.FromHours(7)).DateTime);

    [Fact]
    public async Task C4_deactivate_plan_on_an_empty_unit_sets_inactive_and_end_date()
    {
        var unit = await ActiveUnit("K1");
        var plan = (await Plan(unit, OrganizationChangePlanType.Deactivate, effective: Today.AddDays(1))).Value;
        await _app.ApproveAsync("Organization_Change_Plan", plan.Plan.Id);
        _app.Clock.Now = _app.Clock.Now.AddDays(1);
        Assert.Equal(1, await RunDue());
        var stopped = await Unit(unit);
        Assert.Equal("Inactive", stopped.Status);
        Assert.Equal(Today.AddDays(1), stopped.EffectiveTo);
    }

    [Fact]
    public async Task C4_cancel_needs_reason_and_matching_version_and_is_blocked_after_apply()
    {
        var unit = await ActiveUnit("K1");
        var plan = (await Plan(unit, OrganizationChangePlanType.Rename, name: "Mới")).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CancelOrganizationChangePlanCommand(plan.Plan.Id, V(plan.RowVersion), " "))).Error.Type);
        Assert.Equal(ErrorType.PreconditionFailed, (await _app.Send(new CancelOrganizationChangePlanCommand(plan.Plan.Id, [9, 9], "Đổi ý"))).Error.Type);
        var cancelled = (await _app.Send(new CancelOrganizationChangePlanCommand(plan.Plan.Id, V(plan.RowVersion), "Đổi ý"))).Value;
        Assert.Equal("Cancelled", cancelled.Plan.Status);
        Assert.Equal("ORG_CHANGE_PLAN_CLOSED", (await _app.Send(new CancelOrganizationChangePlanCommand(plan.Plan.Id, V(cancelled.RowVersion), "Lần nữa")))
            .Error.Code);
        // Hủy xong thì lập phương án mới được.
        Assert.True((await Plan(unit, OrganizationChangePlanType.Rename, name: "Mới hơn")).IsSuccess);
    }

    // ---- máy trạng thái (AGENTS quy tắc 3) ----

    [Fact]
    public void C4_state_machine_allows_draft_approved_applied_and_blocks_reapply()
    {
        var plan = OrganizationChangePlan.Create(Guid.NewGuid(), Guid.NewGuid(), OrganizationChangePlanType.Rename, null, "Mới", Today, "Lý do");
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => plan.MarkApplied(null, "Cũ", DateTimeOffset.UnixEpoch)); // chưa duyệt
        plan.Approve();
        plan.MarkApplied(null, "Cũ", DateTimeOffset.UnixEpoch);
        Assert.Equal(OrganizationChangePlanStatus.Applied, plan.Status);
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => plan.MarkApplied(null, "Cũ", DateTimeOffset.UnixEpoch));
        Assert.Throws<Ems.SharedKernel.Domain.DomainException>(() => plan.Cancel("x"));
    }

    public void Dispose() => _app.Dispose();
}
