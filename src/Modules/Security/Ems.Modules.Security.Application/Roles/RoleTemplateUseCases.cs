using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Security.Application.Services;
using Ems.Modules.Security.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Security.Application.Roles;

/// <summary>
/// Một ô của ma trận sổ 06 (nguyên văn) và các quyền gợi ý suy ra từ ô đó. <paramref name="Policy"/>: chính sách phạm vi gợi ý cho các quyền này.
/// </summary>
public sealed record RoleTemplateModuleDto(string Module, string Actions, string Scope, string Approval, string Export, string SensitiveFields, string Policy,
    IReadOnlyList<string> PermissionCodes);

/// <summary>Mẫu vai trò theo 20 vai trò chuẩn của sổ 06 – chỉ là gợi ý ban đầu (sổ ghi "Cần xác nhận chủ nghiệp vụ"); quản trị viên xem lại trước khi lưu.</summary>
public sealed record RoleTemplateDto(string Code, string Name, IReadOnlyList<RoleTemplateModuleDto> Modules, IReadOnlyList<string> ExtraPermissionCodes);

[RequirePermission(SecurityPermissions.Role.Read)]
public sealed record ListRoleTemplatesQuery : IQuery<IReadOnlyList<RoleTemplateDto>>;

/// <summary>
/// Quy tắc suy quyền từ chữ trong ô "Thao tác" (cố định, công khai trên giao diện): Xem → hành động Read; tạo/sửa/trình → Create, Update, Submit, Manage; Báo cáo →
/// Read + Report; Xem và kết luận → Read, Verify, Evaluate; Xem phục vụ duyệt → Read + quyền duyệt việc được giao; Khách hàng/đối tác → chỉ quyền cổng (Portal).
/// Không bao giờ gợi ý quyền nhạy cảm (phải cấp có chủ đích – BR-IAM-02) hay quyền không còn khai báo. Phạm vi: "Đơn vị được giao" → tối đa trong đơn vị;
/// "Bản thân…" → chỉ bản thân; còn lại → theo phân công.
/// </summary>
internal sealed class RoleTemplateHandler(PermissionDirectory directory) : IQueryHandler<ListRoleTemplatesQuery, IReadOnlyList<RoleTemplateDto>>
{
    private static readonly Dictionary<string, string[]> ActionSets = new(StringComparer.Ordinal)
    {
        ["Xem tạo sửa trình"] = ["Read", "Create", "Update", "Submit", "Manage"],
        ["Chỉ xem"] = ["Read"],
        ["Báo cáo"] = ["Read", "Report"],
        ["Xem phục vụ duyệt"] = ["Read"],
        ["Xem; tạo đề nghị"] = ["Read", "Create", "Submit"],
        ["Xem; gửi yêu cầu khi phù hợp"] = ["Read", "Create", "Submit"],
        ["Xem và kết luận"] = ["Read", "Verify", "Evaluate"],
    };

    private const string PortalActions = "Xem; gửi bổ sung khi được phép";
    private const string DecideCode = "SYS.WorkflowTask.Decide";

    /// <summary>
    /// Quyền bổ sung ngoài ma trận sổ 06 do chủ dự án chốt 2026-12-13: Nhân viên tải tệp cho văn bản của chính mình (không có quyền này thì tạo/trình được
    /// nhưng không trình nổi vì văn bản phải có tệp); Ban lãnh đạo và Văn thư ký, phát hành văn bản (ma trận không vai trò nào có). Phạm vi lấy theo ô của
    /// phân hệ trong ma trận (Nhân viên – bản thân).
    /// </summary>
    internal static readonly IReadOnlyList<(string Role, string Code)> OwnerAdditions =
    [
        ("EMP", "DOC.Document.Update"),
        ("LEAD", "DOC.Document.Sign"), ("LEAD", "DOC.Document.Publish"),
        ("DOC", "DOC.Document.Sign"), ("DOC", "DOC.Document.Publish"),
    ];

    public Task<Result<IReadOnlyList<RoleTemplateDto>>> Handle(ListRoleTemplatesQuery query, CancellationToken cancellationToken)
    {
        var codes = directory.Codes.Where(c => directory.Describe(c) is { Sensitive: false }).ToList();
        var templates = RoleTemplateData.Roles.Select(role =>
        {
            // Chữ ô ma trận (tiếng Việt từ sổ 06) là khóa so khớp: suy quyền gợi ý từ chữ gốc, chỉ dịch khi trả ra (đa ngôn ngữ, ADR-0013).
            var cells = RoleTemplateData.Cells.Where(c => c.Role == role.Code).ToList();
            var modules = cells.Select(c => new RoleTemplateModuleDto(c.Module, Texts.T(c.Actions), Texts.T(c.Scope),
                Texts.T(c.Approval), Texts.T(c.Export), Texts.T(c.Sensitive), PolicyFor(c.Scope), Suggest(codes, c.Module, c.Actions))).ToList();
            var extra = new List<string>();
            if (cells.Any(c => c.Actions == "Xem phục vụ duyệt") && codes.Contains(DecideCode)) extra.Add(DecideCode);
            extra.AddRange(OwnerAdditions.Where(a => a.Role == role.Code && codes.Contains(a.Code)).Select(a => a.Code));
            return new RoleTemplateDto(role.Code, Texts.T(role.Name), modules, extra);
        }).ToList();
        return Task.FromResult(Result.Success<IReadOnlyList<RoleTemplateDto>>(templates));
    }

    private static IReadOnlyList<string> Suggest(IReadOnlyList<string> codes, string module, string actions)
    {
        var inModule = codes.Where(c => PermissionDirectory.ModuleOf(c) == module).ToList();
        if (actions == PortalActions) return inModule.Where(c => c.Split('.')[1] == "Portal").Order(StringComparer.Ordinal).ToList();
        if (!ActionSets.TryGetValue(actions, out var allowed)) return [];
        return inModule.Where(c => c.Split('.')[1] != "Portal" && allowed.Contains(c.Split('.')[2])).Order(StringComparer.Ordinal).ToList();
    }

    private static string PolicyFor(string scope) =>
        scope.StartsWith("Đơn vị", StringComparison.Ordinal) ? RoleScopePolicies.Department
        : scope.StartsWith("Bản thân", StringComparison.Ordinal) ? RoleScopePolicies.Self
        : RoleScopePolicies.Assignment;
}
