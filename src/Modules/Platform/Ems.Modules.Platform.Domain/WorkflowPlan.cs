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

    /// <summary>
    /// Trưởng theo cấp quản lý của người trình (chốt 2026-11-28): <c>level</c> = <see cref="ManagerLevels"/>. Người duyệt chốt lúc trình;
    /// cấp mà người được xác định là chính người trình hoặc đã duyệt ở cấp trước thì bỏ qua.
    /// </summary>
    public const string ManagerLevel = "ManagerLevel";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Role, DepartmentManager, Users, ManagerLevel };
}

/// <summary>Các cấp của <see cref="ApproverTypes.ManagerLevel"/>.</summary>
public static class ManagerLevels
{
    /// <summary>Trưởng khoa/phòng: người phụ trách đơn vị công tác chính của người trình.</summary>
    public const string Unit = "Unit";

    /// <summary>Trưởng đơn vị cấp trên: người phụ trách đơn vị cha gần nhất có người phụ trách.</summary>
    public const string Parent = "Parent";

    /// <summary>Trưởng đơn vị cấp cao nhất: người phụ trách đơn vị gốc trên cây tổ chức.</summary>
    public const string Top = "Top";

    /// <summary>Trưởng chi nhánh của đơn vị người trình (bảng mở rộng Branch_Manager).</summary>
    public const string Branch = "Branch";

    public static readonly IReadOnlyList<string> All = [Unit, Parent, Top, Branch];
}

public sealed record ApproverRule(string Type, string? RoleCode, IReadOnlyList<Guid> UserIds, string? Level = null);

/// <summary>
/// Một bước duyệt. Các bước cùng <see cref="Order"/> chạy song song và đều phải được duyệt; bước có <see cref="MinAmount"/>
/// chỉ áp dụng khi hồ sơ có số tiền ≥ mức đó (FR-SYS-002); bước có <see cref="Categories"/> chỉ áp dụng cho hồ sơ thuộc một trong các loại đó
/// (vd mã loại văn bản – chốt 2026-11-28 "tùy loại mà cần nhiều hay ít cấp").
/// <see cref="RequiredForLeaders"/> (chốt 2026-11-28): lãnh đạo đơn vị (trưởng/phó) tự trình thì hồ sơ được duyệt luôn, trừ các bước có cờ này
/// (vd quyết định phải trình lên cấp cao hơn).
/// </summary>
public sealed record WorkflowStep(string Code, string? Name, int Order, ApproverRule Approver, decimal? MinAmount,
    IReadOnlyList<string>? Categories = null, bool RequiredForLeaders = false);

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
            throw Invalid(Texts.F("JSON không hợp lệ: {0}", ex.Message));
        }
        if (document?.Steps is not { Count: > 0 }) throw Invalid("Quy trình phải có ít nhất một bước (steps).");

        var steps = new List<WorkflowStep>();
        foreach (var s in document.Steps)
        {
            var code = s.Code?.Trim();
            if (string.IsNullOrEmpty(code) || code.Length > 50) throw Invalid("Mỗi bước cần code (tối đa 50 ký tự).");
            if (steps.Any(x => x.Code == code)) throw Invalid(Texts.F("Trùng mã bước '{0}'.", code));
            if (s.Order < 1) throw Invalid(Texts.F("Bước '{0}': order phải từ 1.", code));
            if (s.MinAmount < 0) throw Invalid(Texts.F("Bước '{0}': minAmount không được âm.", code));
            var categories = s.Categories?.Select(c => c?.Trim()).Where(c => !string.IsNullOrEmpty(c)).Select(c => c!).Distinct().ToList();
            if (categories?.Any(c => c.Length > 100) == true) throw Invalid(Texts.F("Bước '{0}': mã loại tối đa 100 ký tự.", code));

            var type = s.Approver?.Type?.Trim();
            if (type is null || !ApproverTypes.All.Contains(type))
                throw Invalid(Texts.F("Bước '{0}': approver.type phải là Role, DepartmentManager, Users hoặc ManagerLevel.", code));
            var roleCode = s.Approver!.RoleCode?.Trim();
            var users = s.Approver.UserIds ?? [];
            if (type == ApproverTypes.Role && string.IsNullOrEmpty(roleCode)) throw Invalid(Texts.F("Bước '{0}': thiếu approver.roleCode.", code));
            if (type == ApproverTypes.Users && (users.Count == 0 || users.Contains(Guid.Empty)))
                throw Invalid(Texts.F("Bước '{0}': approver.userIds phải có ít nhất một tài khoản.", code));
            var level = s.Approver.Level?.Trim();
            if (type == ApproverTypes.ManagerLevel && (level is null || !ManagerLevels.All.Contains(level)))
                throw Invalid(Texts.F("Bước '{0}': approver.level phải là Unit, Parent, Top hoặc Branch.", code));

            steps.Add(new WorkflowStep(code, s.Name?.Trim(), s.Order,
                new ApproverRule(type, roleCode, users.Distinct().ToList(), type == ApproverTypes.ManagerLevel ? level : null), s.MinAmount,
                categories is { Count: > 0 } ? categories : null, s.RequiredForLeaders ?? false));
        }

        return new WorkflowPlan(document.ForbidSelfFinalApproval ?? true, steps.OrderBy(s => s.Order).ToList());
    }

    /// <summary>
    /// Các bước áp dụng cho hồ sơ có số tiền <paramref name="amount"/> (null = hồ sơ không có số tiền → bỏ bước có mức tiền)
    /// và loại <paramref name="category"/> (bước có danh sách loại chỉ áp dụng khi loại hồ sơ nằm trong danh sách, không phân biệt hoa thường).
    /// </summary>
    public IReadOnlyList<WorkflowStep> ApplicableSteps(decimal? amount, string? category = null) =>
        Steps.Where(s => s.MinAmount is null || (amount is not null && amount >= s.MinAmount))
            .Where(s => s.Categories is null || (category is not null && s.Categories.Contains(category.Trim(), StringComparer.OrdinalIgnoreCase)))
            .ToList();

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
        public List<string?>? Categories { get; set; }
        public bool? RequiredForLeaders { get; set; }
        public ApproverDocument? Approver { get; set; }
    }

    private sealed class ApproverDocument
    {
        public string? Type { get; set; }
        public string? RoleCode { get; set; }
        public List<Guid>? UserIds { get; set; }
        public string? Level { get; set; }
    }
}
