using System.Net.Mail;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Platform.Contracts;
using FluentValidation;

namespace Ems.Modules.HumanResource.Application.Personnel;

// FR-HR-008 tự phục vụ, UAT-024 – chốt 2026-11-13: nhân viên xem hồ sơ của mình và đề nghị sửa thông tin cá nhân; duyệt qua SYS rồi mới đổi hồ sơ gốc.
// Lệnh tự phục vụ chỉ cần đăng nhập ([AllowAuthenticated]) – luôn theo tài khoản gắn nhân viên, không theo quyền HR.

[AllowAuthenticated]
public sealed record GetMyProfileQuery : IQuery<MyProfileDto>;

[AllowAuthenticated]
public sealed record CreateMyChangeRequestCommand(IReadOnlyDictionary<string, string?> Changes, string Reason) : ICommand<EmployeeChangeRequestViewDto>;

[AllowAuthenticated]
public sealed record UpdateMyChangeRequestCommand(Guid Id, byte[] RowVersion, IReadOnlyDictionary<string, string?> Changes, string Reason)
    : ICommand<EmployeeChangeRequestViewDto>;

/// <summary>Tải chứng từ: hệ thống thay mặt tạo văn bản DOC liên kết với đề nghị (chốt 2026-11-13).</summary>
[AllowAuthenticated]
public sealed record AttachChangeRequestEvidenceCommand(Guid Id, string FileName, Stream Content) : ICommand<EmployeeChangeRequestViewDto>;

[AllowAuthenticated]
public sealed record SubmitMyChangeRequestCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[AllowAuthenticated]
public sealed record CancelMyChangeRequestCommand(Guid Id, byte[] RowVersion) : ICommand<EmployeeChangeRequestViewDto>;

/// <summary>Người lập hoặc người xem được nhân viên theo HR.Employee.Read.</summary>
[AllowAuthenticated]
public sealed record GetChangeRequestQuery(Guid Id) : IQuery<EmployeeChangeRequestViewDto>;

[AllowAuthenticated]
public sealed record GetChangeRequestEvidenceQuery(Guid Id) : IQuery<DocumentFileContent>;

[RequirePermission(HumanResourcePermissions.Employee.Read)]
public sealed record ListChangeRequestsQuery(Guid? EmployeeId, EmployeeChangeRequestStatus? Status) : IQuery<IReadOnlyList<EmployeeChangeRequestViewDto>>;

/// <summary>Kiểm tra giá trị mới theo đúng ràng buộc hồ sơ nhân viên.</summary>
internal static class ChangeValueRules
{
    public static string? Problem(string field, string? value) => field switch
    {
        ChangeFields.Name when string.IsNullOrWhiteSpace(value) => Texts.T("Họ tên không được để trống."),
        ChangeFields.Name when value!.Trim().Length > 200 => Texts.T("Họ tên tối đa 200 ký tự."),
        ChangeFields.BirthDate when !string.IsNullOrWhiteSpace(value) && !DateOnly.TryParseExact(value, "yyyy-MM-dd", out _) => Texts.T("Ngày sinh dạng yyyy-MM-dd."),
        ChangeFields.Email when !string.IsNullOrWhiteSpace(value) && (value.Length > 320 || !MailAddress.TryCreate(value.Trim(), out _)) => Texts.T("Email không hợp lệ."),
        ChangeFields.Phone when !string.IsNullOrWhiteSpace(value) && Ems.SharedKernel.Domain.PhoneNumbers.Normalize(value, out var phoneOk) is var _ && !phoneOk =>
            Texts.T("Số điện thoại không hợp lệ: dùng dạng 0xxxxxxxxx hoặc +84xxxxxxxxx (10–11 chữ số)."),
        ChangeFields.IdentityNumber when value?.Trim().Length > 50 => Texts.T("Số CCCD tối đa 50 ký tự."),
        _ when !ChangeFields.All.Contains(field) => Texts.T("Chỉ đề nghị sửa họ tên, ngày sinh, email, điện thoại, số CCCD."),
        _ => null,
    };

    public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal sealed class ChangeRequestValidator : AbstractValidator<CreateMyChangeRequestCommand>
{
    public ChangeRequestValidator()
    {
        RuleFor(x => x.Reason).RequiredText(1000);
        RuleFor(x => x.Changes).Cascade(CascadeMode.Stop).NotNull().Must(c => c.Count > 0).WithMessage(_ => Texts.T("Chọn ít nhất một trường cần sửa."));
        RuleForEach(x => x.Changes).Must(kv => ChangeValueRules.Problem(kv.Key, kv.Value) is null)
            .WithMessage((_, kv) => ChangeValueRules.Problem(kv.Key, kv.Value)).When(x => x.Changes is not null);
    }
}

internal sealed class UpdateChangeRequestValidator : AbstractValidator<UpdateMyChangeRequestCommand>
{
    public UpdateChangeRequestValidator()
    {
        RuleFor(x => x.Reason).RequiredText(1000);
        RuleFor(x => x.Changes).Cascade(CascadeMode.Stop).NotNull().Must(c => c.Count > 0).WithMessage(_ => Texts.T("Chọn ít nhất một trường cần sửa."));
        RuleForEach(x => x.Changes).Must(kv => ChangeValueRules.Problem(kv.Key, kv.Value) is null)
            .WithMessage((_, kv) => ChangeValueRules.Problem(kv.Key, kv.Value)).When(x => x.Changes is not null);
    }
}

internal sealed class AttachEvidenceValidator : AbstractValidator<AttachChangeRequestEvidenceCommand>
{
    public AttachEvidenceValidator()
    {
        RuleFor(x => x.FileName).Must(n => !string.IsNullOrWhiteSpace(Path.GetFileName(n))).WithMessage(_ => Texts.T("Thiếu tên tệp."));
        RuleFor(x => x.Content).NotNull().Must(s => s.CanRead && s.CanSeek).WithMessage(_ => Texts.T("Nội dung tệp không đọc được."));
    }
}
