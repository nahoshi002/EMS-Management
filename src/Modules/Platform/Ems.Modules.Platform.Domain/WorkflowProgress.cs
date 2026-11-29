using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Domain;

/// <summary>
/// Tiến trình duyệt thuần (không I/O) trên toàn bộ task của một quy trình (FR-SYS-002, FR-SYS-003):
/// <list type="bullet">
/// <item>Nhóm bước theo <c>order</c>: chạy lần lượt; các bước cùng nhóm chạy song song và đều phải được duyệt.</item>
/// <item>Một bước có nhiều người được giao: một người duyệt là xong bước, task còn lại đóng.</item>
/// <item>Từ chối hoặc trả bổ sung ở bất kỳ bước nào kết thúc quy trình.</item>
/// <item>Duyệt hết nhóm cuối mới Approved – "duyệt hết bước mới phát hành nghiệp vụ".</item>
/// </list>
/// </summary>
public static class WorkflowProgress
{
    public static int OrderOf(WorkflowPlan plan, string stepCode) =>
        plan.Find(stepCode)?.Order ?? throw new Ems.SharedKernel.Domain.DomainException(
            Error.Failure("WORKFLOW_STEP_UNKNOWN", Texts.F("Bước '{0}' không có trong phiên bản quy trình.", stepCode)));

    /// <summary>Task thuộc nhóm bước cuối của quy trình này (sau khi đã lọc bước theo mức tiền lúc trình).</summary>
    public static bool IsFinalGroup(WorkflowPlan plan, IReadOnlyCollection<WorkflowTask> tasks, WorkflowTask task) =>
        OrderOf(plan, task.StepCode) == tasks.Max(t => OrderOf(plan, t.StepCode));

    /// <summary>Áp quyết định vừa ghi trên <paramref name="decided"/> vào các task còn lại và quy trình.</summary>
    public static void Apply(WorkflowInstance instance, WorkflowPlan plan, IReadOnlyCollection<WorkflowTask> tasks, WorkflowTask decided)
    {
        switch (decided.Decision)
        {
            case WorkflowTaskDecision.Rejected:
                CloseOpen(tasks);
                instance.Complete(WorkflowInstanceStatus.Rejected);
                return;
            case WorkflowTaskDecision.Returned:
                CloseOpen(tasks);
                instance.Complete(WorkflowInstanceStatus.Needs_Revision);
                return;
        }

        // Approved: những người khác cùng bước không cần quyết nữa.
        CloseOpen(tasks.Where(t => t.StepCode == decided.StepCode));

        var order = OrderOf(plan, decided.StepCode);
        var groupDone = tasks.Where(t => OrderOf(plan, t.StepCode) == order).Select(t => t.StepCode).Distinct()
            .All(code => tasks.Any(t => t.StepCode == code && t.Decision == WorkflowTaskDecision.Approved));
        if (!groupDone) return;

        var waiting = tasks.Where(t => t.Status == WorkflowTaskStatus.Waiting).ToList();
        if (waiting.Count == 0)
        {
            instance.Complete(WorkflowInstanceStatus.Approved);
            return;
        }

        var next = waiting.Min(t => OrderOf(plan, t.StepCode));
        foreach (var task in waiting.Where(t => OrderOf(plan, t.StepCode) == next)) task.Activate();
    }

    public static void CloseOpen(IEnumerable<WorkflowTask> tasks)
    {
        foreach (var task in tasks) task.Close();
    }
}
