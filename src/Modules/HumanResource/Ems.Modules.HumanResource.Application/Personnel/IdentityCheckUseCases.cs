using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Personnel;

// Xác thực căn cước công dân (kế hoạch bước 6 – chủ dự án chốt 2026-12-06): nhân viên gửi ảnh hai mặt + chuỗi QR (quét trên app; không có thì máy chủ
// đọc QR từ ảnh). Hệ thống lập đề nghị sửa thông tin (FR-HR-008) với các trường thẻ khác hồ sơ (hoặc không đổi trường nào – chỉ xác thực), chứng từ
// là ảnh ghép hai mặt; Nhân sự đối chiếu và duyệt qua SYS → hồ sơ cập nhật, lần xác thực "Đã xác thực". Số CCCD/ảnh thẻ: trường hạn chế FR-IAM-005.

/// <summary>Đọc QR và ghép ảnh – hạ tầng cài bằng OpenCV (QRCodeDetector), chạy trên máy chủ EMS.</summary>
public interface IIdentityImageTools
{
    /// <summary>Chuỗi QR đọc được trong ảnh; không có/không đọc được → null.</summary>
    string? DecodeQr(byte[] image);

    /// <summary>Ghép mặt trước (trên) và mặt sau (dưới) thành một ảnh JPEG làm chứng từ.</summary>
    byte[] Combine(byte[] front, byte[] back);
}

/// <param name="Differences">Chỗ khác giữa hồ sơ hiện tại và thẻ (số CCCD bị che khi người xem không có quyền).</param>
/// <param name="QrRead">Đọc được QR (trên app hoặc từ ảnh); false → Nhân sự đối chiếu trực tiếp trên ảnh.</param>
public sealed record IdentityCheckViewDto(Guid Id, Guid ChangeRequestId, Guid EmployeeId, string Source, bool QrRead, string? Number, string? OldNumber,
    string? Name, DateOnly? BirthDate, string? Sex, string? Address, DateOnly? IssueDate, string Status, DateTimeOffset CreatedAt, DateTimeOffset? VerifiedAt,
    IReadOnlyList<IdentityDifferenceDto> Differences, bool CanViewImages, EmployeeChangeRequestViewDto Request);

public sealed record IdentityDifferenceDto(string Field, string? ProfileValue, string? CardValue);

public sealed record IdentityImage(Stream Content, string ContentType);

/// <param name="Qr">Chuỗi QR quét trên app (tùy chọn).</param>
/// <param name="UpdateProfile">true (mặc định): đề nghị sửa hồ sơ theo thẻ cho các trường khác (số CCCD, họ tên, ngày sinh); false: chỉ xác thực thẻ.</param>
[AllowAuthenticated]
public sealed record SubmitIdentityCheckCommand(string? Qr, byte[] Front, byte[] Back, bool UpdateProfile, string? Reason) : ICommand<IdentityCheckViewDto>;

/// <summary>Người lập (chính nhân viên) hoặc người xem được nhân viên theo HR.Employee.Read.</summary>
[AllowAuthenticated]
public sealed record GetIdentityCheckQuery(Guid ChangeRequestId) : IQuery<IdentityCheckViewDto>;

/// <summary>Ảnh thẻ: chính nhân viên, hoặc người xem được nhân viên VÀ có HR.Employee.Identity; mỗi lần xem ghi nhật ký.</summary>
[AllowAuthenticated]
public sealed record GetIdentityCheckImageQuery(Guid ChangeRequestId, bool Back) : IQuery<IdentityImage>;

internal sealed class IdentityCheckHandlers(
    IHumanResourceDbContext db,
    PersonnelAccess access,
    IFileStore files,
    IIdentityImageTools images,
    IDocumentsModuleApi documents,
    IScopeDenials denials) :
    ICommandHandler<SubmitIdentityCheckCommand, IdentityCheckViewDto>,
    IQueryHandler<GetIdentityCheckQuery, IdentityCheckViewDto>,
    IQueryHandler<GetIdentityCheckImageQuery, IdentityImage>
{
    private const string Mask = "••••••";

    public async Task<Result<IdentityCheckViewDto>> Handle(SubmitIdentityCheckCommand command, CancellationToken cancellationToken)
    {
        // Luôn theo tài khoản gắn nhân viên – không gửi CCCD thay người khác (C7).
        if (await access.MyEmployeeAsync(cancellationToken) is not { } me) return ChangeRequestErrors.NoLinkedEmployee;
        if (ImageType(command.Front) is null || ImageType(command.Back) is null) return IdentityCheckErrors.PhotosRequired; // C4: thiếu ảnh/không phải JPEG, PNG
        if (await db.EmployeeChangeRequests.AnyAsync(r => r.EmployeeId == me && (r.Status == EmployeeChangeRequestStatus.Draft
                                                                                 || r.Status == EmployeeChangeRequestStatus.Pending_Approval), cancellationToken))
            return ChangeRequestErrors.OtherPending;

        // QR: chuỗi app gửi (sai định dạng → báo lỗi rõ, C1); không có → đọc từ ảnh mặt sau (thẻ 2024) rồi mặt trước (thẻ gắn chip).
        CccdData? data = null;
        var source = EmployeeIdentityCheckSource.None;
        if (!string.IsNullOrWhiteSpace(command.Qr))
        {
            var parsed = CccdQrParser.Parse(command.Qr);
            if (parsed.IsFailure) return parsed.Error;
            (data, source) = (parsed.Value, EmployeeIdentityCheckSource.App_Scan);
        }
        else
        {
            foreach (var image in new[] { command.Back, command.Front })
                if (images.DecodeQr(image) is { } text && CccdQrParser.Parse(text) is { IsSuccess: true } parsed)
                {
                    (data, source) = (parsed.Value, EmployeeIdentityCheckSource.Image);
                    break;
                }
        }

        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == me, cancellationToken);
        var items = new List<ChangeItem>();
        if (data is not null && command.UpdateProfile)
        {
            var card = new Dictionary<string, string?>
            {
                [ChangeFields.IdentityNumber] = data.Number,
                [ChangeFields.Name] = data.Name,
                [ChangeFields.BirthDate] = data.BirthDate?.ToString("yyyy-MM-dd"),
            };
            foreach (var (field, value) in card)
            {
                var old = employee.CurrentValue(field);
                var same = field == ChangeFields.Name
                    ? string.Equals(old?.Trim(), value?.Trim(), StringComparison.CurrentCultureIgnoreCase) // QR in hoa: không coi là khác
                    : string.Equals(old ?? "", value ?? "", StringComparison.Ordinal);
                if (!same && value is not null) items.Add(new ChangeItem(field, old, value));
            }
        }

        // Ảnh gốc vào kho tệp (chỉ ghi thêm); chứng từ đề nghị = ảnh ghép hai mặt (DOC) để người duyệt xem ở màn duyệt sẵn có.
        var front = await files.PutAsync(access.CompanyId, new MemoryStream(command.Front), cancellationToken);
        var back = await files.PutAsync(access.CompanyId, new MemoryStream(command.Back), cancellationToken);
        var reason = string.IsNullOrWhiteSpace(command.Reason) ? Texts.T("Xác thực căn cước công dân.") : command.Reason.Trim();
        var request = EmployeeChangeRequest.CreateIdentityCheck(access.CompanyId, me, items, reason);
        db.EmployeeChangeRequests.Add(request);
        var check = EmployeeIdentityCheck.Create(access.CompanyId, me, request.Id, source, data, front.StorageKey, back.StorageKey);
        db.EmployeeIdentityChecks.Add(check);
        await db.SaveChangesAsync(cancellationToken); // DOC kiểm tra đề nghị nguồn đã tồn tại trước khi lập văn bản chứng từ

        var evidence = await documents.CreateSystemEvidenceAsync("Ảnh căn cước công dân (mặt trước, mặt sau)", "cccd.jpg",
            new MemoryStream(images.Combine(command.Front, command.Back)), ChangeRequestWorkflow.Type, request.Id, cancellationToken);
        if (evidence.IsFailure)
        {
            // Không để lại đề nghị nháp thiếu chứng từ (sẽ chặn lần gửi lại vì "đang có đề nghị mở"): hủy cả đề nghị và lần xác thực (không xóa cứng).
            request.Cancel();
            check.Cancel();
            await db.SaveChangesAsync(cancellationToken);
            return evidence.Error;
        }
        request.AttachEvidence(evidence.Value.Id);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(check, request, owner: true, cancellationToken);
    }

    public async Task<Result<IdentityCheckViewDto>> Handle(GetIdentityCheckQuery query, CancellationToken cancellationToken)
    {
        var found = await FindAsync(query.ChangeRequestId, cancellationToken);
        if (found.IsFailure) return found.Error;
        var (check, request, owner) = found.Value;
        return await ViewAsync(check, request, owner, cancellationToken);
    }

    public async Task<Result<IdentityImage>> Handle(GetIdentityCheckImageQuery query, CancellationToken cancellationToken)
    {
        var found = await FindAsync(query.ChangeRequestId, cancellationToken);
        if (found.IsFailure) return found.Error;
        var (check, _, owner) = found.Value;
        if (!owner && !await access.HasAsync(HumanResourcePermissions.Employee.Identity, cancellationToken)) return CommonErrors.Forbidden; // C6
        await using var stream = await files.OpenReadAsync(query.Back ? check.BackKey : check.FrontKey, cancellationToken);
        if (stream is null) return IdentityCheckErrors.NotFound;
        var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, cancellationToken);
        bytes.Position = 0;
        if (!owner)
        {
            db.RecordAccess(nameof(EmployeeIdentityCheck), check.Id, query.Back ? "View_Identity_Back" : "View_Identity_Front");
            await db.SaveChangesAsync(cancellationToken);
        }
        return new IdentityImage(bytes, ImageType(bytes.ToArray()) ?? "application/octet-stream");
    }

    /// <summary>Loại ảnh theo chữ ký tệp (không tin tên/Content-Type do máy khách gửi): JPEG hoặc PNG, khác → null.</summary>
    internal static string? ImageType(byte[] data) => data switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "image/png",
        _ => null,
    };

    private async Task<Result<(EmployeeIdentityCheck Check, EmployeeChangeRequest Request, bool Owner)>> FindAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var check = await db.EmployeeIdentityChecks.AsNoTracking().FirstOrDefaultAsync(c => c.EmployeeChangeRequestId == requestId, cancellationToken);
        if (check is null) return IdentityCheckErrors.NotFound;
        var request = await db.EmployeeChangeRequests.AsNoTracking().FirstAsync(r => r.Id == requestId, cancellationToken);
        if (await access.MyEmployeeAsync(cancellationToken) == check.EmployeeId) return (check, request, true);
        if (await access.CanSeeEmployeeAsync(HumanResourcePermissions.Employee.Read, check.EmployeeId, cancellationToken)) return (check, request, false);
        denials.OutOfScope("Employee_Change_Request", requestId); // LN-C17: có thật nhưng ngoài phạm vi → ghi Access_Denied
        return IdentityCheckErrors.NotFound;
    }

    private async Task<IdentityCheckViewDto> ViewAsync(EmployeeIdentityCheck check, EmployeeChangeRequest request, bool owner, CancellationToken cancellationToken)
    {
        var identity = owner || await access.HasAsync(HumanResourcePermissions.Employee.Identity, cancellationToken);
        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == check.EmployeeId, cancellationToken);
        string? Hide(string field, string? value) => field == ChangeFields.IdentityNumber && !identity && value is not null ? Mask : value;
        var differences = check.Differences(employee.IdentityNumber, employee.Name, employee.BirthDate)
            .Select(d => new IdentityDifferenceDto(d.Field, Hide(d.Field, d.ProfileValue), Hide(d.Field, d.CardValue))).ToList();
        var items = request.GetItems().Select(i => new ChangeItemDto(i.Field, Hide(i.Field, i.OldValue), Hide(i.Field, i.NewValue))).ToList();
        var view = new EmployeeChangeRequestViewDto(request.ToDto(), employee.Code, employee.Name, items, request.NeedsEvidence, "cccd.jpg", IdentityCheck: true);
        return new IdentityCheckViewDto(check.Id, check.EmployeeChangeRequestId, check.EmployeeId, check.Source.ToString(), check.Source != EmployeeIdentityCheckSource.None,
            identity ? check.Number : check.Number is null ? null : Mask, identity ? check.OldNumber : check.OldNumber is null ? null : Mask,
            check.Name, check.BirthDate, check.Sex, identity ? check.Address : check.Address is null ? null : Mask, check.IssueDate,
            check.Status.ToString(), check.CreatedAt, check.VerifiedAt, differences, identity, view);
    }
}
