using System.Text.Json;
using Ems.SharedKernel.Domain;

namespace Ems.Modules.Communication.Domain;

/// <summary>Mã mẫu email và phân hệ áp dụng (FR-EML-001, API-EML-11). Ngừng dùng thay cho xóa.</summary>
public sealed partial class EmailTemplate
{
    public static EmailTemplate Create(Guid companyId, string code, string name, string moduleCode)
    {
        var template = new EmailTemplate { CompanyId = Guard.Required(companyId, "companyId"), Status = EmailTemplateStatus.Active };
        template.Code = Guard.Required(code, "code", 50);
        template.Update(name, moduleCode);
        return template;
    }

    public bool IsActive => Status == EmailTemplateStatus.Active;

    public void Update(string name, string moduleCode)
    {
        Name = Guard.Required(name, "name", 200);
        ModuleCode = Guard.Required(moduleCode, "moduleCode", 30).ToUpperInvariant();
    }

    public void ChangeStatus(EmailTemplateStatus status) => Status = status;
}

/// <summary>
/// Nội dung mẫu có phiên bản (FR-EML-001, API-EML-12). <code>Draft ─Activate→ Active ─(phiên bản mới phát hành)→ Retired</code>
/// Chỉ bản nháp được sửa; thư đã gửi giữ nội dung đã kết xuất nên đổi mẫu không ảnh hưởng lịch sử (BR-EML-01).
/// Biến dùng trong tiêu đề/nội dung phải nằm trong <c>Allowed_Variables</c> (FR-EML-003).
/// </summary>
public sealed partial class EmailTemplateVersion
{
    private static readonly StateMachine<EmailTemplateVersionStatus> Transitions = new StateMachine<EmailTemplateVersionStatus>("EML_TEMPLATE_VERSION")
        .Allow(EmailTemplateVersionStatus.Draft, EmailTemplateVersionStatus.Active)
        .Allow(EmailTemplateVersionStatus.Active, EmailTemplateVersionStatus.Retired);

    public static EmailTemplateVersion Create(Guid companyId, Guid templateId, int versionNumber, string subject, string body,
        IReadOnlyCollection<string> allowedVariables)
    {
        var version = new EmailTemplateVersion
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EmailTemplateId = Guard.Required(templateId, "templateId"),
            VersionNumber = versionNumber,
            Status = EmailTemplateVersionStatus.Draft,
        };
        version.SetContent(subject, body, allowedVariables);
        return version;
    }

    public IReadOnlyList<string> Variables => JsonSerializer.Deserialize<List<string>>(AllowedVariables) ?? [];

    public void Update(string subject, string body, IReadOnlyCollection<string> allowedVariables)
    {
        Guard.Against(Status != EmailTemplateVersionStatus.Draft, CommunicationErrors.TemplateVersionNotDraft);
        SetContent(subject, body, allowedVariables);
    }

    public void Activate() => Status = Transitions.Move(Status, EmailTemplateVersionStatus.Active);

    public void Retire() => Status = Transitions.Move(Status, EmailTemplateVersionStatus.Retired);

    private void SetContent(string subject, string body, IReadOnlyCollection<string> allowedVariables)
    {
        var allowed = allowedVariables.Select(v => v.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        Guard.Against(allowed.Any(v => !TemplateText.IsValidName(v)), CommunicationErrors.VariableNameInvalid);
        Subject = Guard.Required(subject, "subject", 500);
        Body = Guard.Required(body, "body", int.MaxValue);
        var unknown = TemplateText.VariablesIn(Subject, Body).Except(allowed).ToList();
        Guard.Against(unknown.Count > 0, CommunicationErrors.VariablesNotAllowed(unknown));
        AllowedVariables = JsonSerializer.Serialize(allowed);
    }
}
