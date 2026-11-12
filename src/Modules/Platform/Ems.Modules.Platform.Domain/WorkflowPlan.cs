using System.Text.Json;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Platform.Domain;

/// <summary>Nguồn người duyệt của một bước (NV-02 đã chốt phương án).</summary>
public static class ApproverTypes
{
    /// <summary>Mọi tài khoản đang có vai trò IAM <c>roleCode</c>; một người quyết là xong bước.</summary>
    public const string Role = "Role";

    /// <summary>Người phụ trách đơn vị công tác chính của người trình, chốt lúc trình (FR-ORG: quy trình đang chạy giữ người duyệt đã xác định).</summary>
    public const string DepartmentManager = "DepartmentManager";

    /// <summary>Danh sách tài khoản cụ thể <c>userIds</c>; một người quyết là xong bước.</summary>
    public const string Users = "Users";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Role, DepartmentManager, Users };
}

public sealed record ApproverRule(string Type, string? RoleCode, IReadOnlyList<Guid> UserIds);

/// <summary>
/// Một bước duyệt. Các bước cùng <see cref="Order"/> chạy song song và đều phải được duyệt; bước có <see cref="MinAmount"/>
/// chỉ áp dụng khi hồ sơ có số tiền ≥ mức đó (FR-SYS-002).
/// </summary>
public sealed record WorkflowStep(string Code, string? Name, int Order, ApproverRule Approver, decimal? MinAmount);

/// <summary>
/// Nội dung có cấu trúc của Workflow_Version_Definition (JSON). Ví dụ:
/// <code>
/// { "forbidSelfFinalApproval": true,
///   "steps": [
///     { "code": "KIEM_TRA", "name": "Kiểm tra", "order": 1, "approver": { "type": "Role", "roleCode": "DOC_CHECK" } },
///     { "code": "QUAN_LY",  "order": 2, "approver": { "type": "DepartmentManager" } },
///     { "code": "TAI_CHINH", "order": 2, "approver": { "type": "Users", "userIds": ["…"] }, "minAmount": 50000000 } ] }
/// </code>
/// <see cref="ForbidSelfFinalApproval"/> mặc định true: người lập/người trình không duyệt nhóm bước cuối (FR-SYS-004, BR-WF-01).
/// </summary>
public sealed record WorkflowPlan(bool ForbidSelfFinalApproval, IReadOnlyList<WorkflowStep> Steps)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Đọc và kiểm tra cấu trúc; sai thì ném lỗi Validation <c>WORKFLOW_DEFINITION_INVALID</c> (400).</summary>
    public static WorkflowPlan Parse(string json)
    {
        PlanDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<PlanDocument>(json, Json);
        }
        catch (JsonException ex)
        {
            throw Invalid($"JSON không hợp lệ: {ex.Message}");
        }
        if (document?.Steps is not { Count: > 0 }) throw Invalid("Quy trình phải có ít nhất một bước (steps).");

        var steps = new List<WorkflowStep>();
        foreach (var s in document.Steps)
        {
            var code = s.Code?.Trim();
            if (string.IsNullOrEmpty(code) || code.Length > 50) throw Invalid("Mỗi bước cần code (tối đa 50 ký tự).");
            if (steps.Any(x => x.Code == code)) throw Invalid($"Trùng mã bước '{code}'.");
            if (s.Order < 1) throw Invalid($"Bước '{code}': order phải từ 1.");
            if (s.MinAmount < 0) throw Invalid($"Bước '{code}': minAmount không được âm.");

            var type = s.Approver?.Type?.Trim();
            if (type is null || !ApproverTypes.All.Contains(type))
                throw Invalid($"Bước '{code}': approver.type phải là Role, DepartmentManager hoặc Users.");
            var roleCode = s.Approver!.RoleCode?.Trim();
            var users = s.Approver.UserIds ?? [];
            if (type == ApproverTypes.Role && string.IsNullOrEmpty(roleCode)) throw Invalid($"Bước '{code}': thiếu approver.roleCode.");
            if (type == ApproverTypes.Users && (users.Count == 0 || users.Contains(Guid.Empty)))
                throw Invalid($"Bước '{code}': approver.userIds phải có ít nhất một tài khoản.");

            steps.Add(new WorkflowStep(code, s.Name?.Trim(), s.Order, new ApproverRule(type, roleCode, users.Distinct().ToList()), s.MinAmount));
        }

        return new WorkflowPlan(document.ForbidSelfFinalApproval ?? true, steps.OrderBy(s => s.Order).ToList());
    }

    /// <summary>Các bước áp dụng cho hồ sơ có số tiền <paramref name="amount"/> (null = hồ sơ không có số tiền → bỏ bước có mức tiền).</summary>
    public IReadOnlyList<WorkflowStep> ApplicableSteps(decimal? amount) =>
        Steps.Where(s => s.MinAmount is null || (amount is not null && amount >= s.MinAmount)).ToList();

    public WorkflowStep? Find(string stepCode) => Steps.FirstOrDefault(s => s.Code == stepCode);

    private static DomainException Invalid(string message) =>
        new(Error.Validation("WORKFLOW_DEFINITION_INVALID", message,
            new Dictionary<string, string[]> { ["definition"] = [message] }));

    private sealed class PlanDocument
    {
        public bool? ForbidSelfFinalApproval { get; set; }
        public List<StepDocument>? Steps { get; set; }
    }

    private sealed class StepDocument
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public int Order { get; set; }
        public decimal? MinAmount { get; set; }
        public ApproverDocument? Approver { get; set; }
    }

    private sealed class ApproverDocument
    {
        public string? Type { get; set; }
        public string? RoleCode { get; set; }
        public List<Guid>? UserIds { get; set; }
    }
}
