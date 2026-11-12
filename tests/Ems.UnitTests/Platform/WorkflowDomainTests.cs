using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Domain;

namespace Ems.UnitTests.Platform;

public class WorkflowDomainTests
{
    private static readonly Guid Company = Guid.NewGuid();

    [Fact]
    public void FR_SYS_002_amount_condition_selects_steps()
    {
        var plan = WorkflowPlan.Parse("""
            { "steps": [
              { "code": "QUAN_LY", "order": 1, "approver": { "type": "DepartmentManager" } },
              { "code": "GIAM_DOC", "order": 2, "approver": { "type": "Role", "roleCode": "LEAD" }, "minAmount": 50000000 } ] }
            """);

        Assert.True(plan.ForbidSelfFinalApproval); // mặc định cấm tự duyệt cuối
        Assert.Equal(new[] { "QUAN_LY" }, plan.ApplicableSteps(10_000_000).Select(s => s.Code));
        Assert.Equal(new[] { "QUAN_LY", "GIAM_DOC" }, plan.ApplicableSteps(50_000_000).Select(s => s.Code));
        Assert.Equal(new[] { "QUAN_LY" }, plan.ApplicableSteps(null).Select(s => s.Code)); // hồ sơ không có số tiền
    }

    [Fact]
    public void Instance_status_machine_allowed_and_blocked()
    {
        var instance = WorkflowInstance.CreateDraft(Company, Guid.NewGuid(), "Document", Guid.NewGuid(), "v1");
        Assert.Throws<DomainException>(() => instance.StartReview());                              // Draft → In_Review bị chặn
        Assert.Throws<DomainException>(() => instance.Complete(WorkflowInstanceStatus.Approved));  // chưa trình

        instance.Submit(Guid.NewGuid(), "v1");
        instance.StartReview();
        instance.Complete(WorkflowInstanceStatus.Approved);
        Assert.Throws<DomainException>(() => instance.Cancel()); // đã kết thúc
        Assert.Single(instance.GetDomainEvents());
    }

    [Fact]
    public void Task_decision_is_once_and_reject_requires_reason()
    {
        var task = WorkflowTask.Create(Company, Guid.NewGuid(), Guid.NewGuid(), "S1", pending: false);
        Assert.Throws<DomainException>(() => task.Decide(WorkflowTaskDecision.Approved, null, DateTimeOffset.UtcNow, null)); // Waiting

        task.Activate();
        Assert.Throws<DomainException>(() => task.Decide(WorkflowTaskDecision.Rejected, " ", DateTimeOffset.UtcNow, null));
        task.Decide(WorkflowTaskDecision.Approved, null, DateTimeOffset.UtcNow, null);
        Assert.Throws<DomainException>(() => task.Decide(WorkflowTaskDecision.Approved, null, DateTimeOffset.UtcNow, null));
    }
}
