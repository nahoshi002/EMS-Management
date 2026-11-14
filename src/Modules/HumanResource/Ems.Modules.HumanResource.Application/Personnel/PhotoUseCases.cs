using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Personnel;

// Ảnh đại diện nhân viên (chốt 2026-11-14): nhân viên tự tải/gỡ ảnh của mình (áp dụng ngay, không qua duyệt); Nhân sự có HR.Employee.Update trong phạm vi
// thay hoặc gỡ ảnh (gỡ cần lý do). Ảnh cũ giữ lịch sử. Xem ảnh: chính nhân viên hoặc người có HR.Employee.Read trong phạm vi.

/// <summary>Ảnh đang dùng: <paramref name="PhotoId"/> đổi mỗi lần thay ảnh (web dùng để làm mới bộ nhớ đệm).</summary>
public sealed record EmployeePhotoDto(Guid EmployeeId, Guid PhotoId, string ContentType, int SizeBytes, DateTimeOffset UploadedAt);

public sealed record EmployeePhotoFile(Stream Content, string ContentType, Guid PhotoId);

[AllowAuthenticated]
public sealed record UploadMyPhotoCommand(Stream Content) : ICommand<EmployeePhotoDto>;

[AllowAuthenticated]
public sealed record RemoveMyPhotoCommand : ICommand<bool>;

[AllowAuthenticated]
public sealed record GetMyPhotoQuery : IQuery<EmployeePhotoFile>;

[RequirePermission(HumanResourcePermissions.Employee.Update)]
public sealed record UploadEmployeePhotoCommand(Guid EmployeeId, Stream Content) : ICommand<EmployeePhotoDto>;

[RequirePermission(HumanResourcePermissions.Employee.Update)]
public sealed record RemoveEmployeePhotoCommand(Guid EmployeeId, string Reason) : ICommand<bool>;

/// <summary>Quyền kiểm tra trong xử lý: chính nhân viên, hoặc HR.Employee.Read trong phạm vi.</summary>
[AllowAuthenticated]
public sealed record GetEmployeePhotoQuery(Guid EmployeeId) : IQuery<EmployeePhotoFile>;

internal sealed class PhotoHandlers(IHumanResourceDbContext db, PersonnelAccess access, IFileStore files) :
    ICommandHandler<UploadMyPhotoCommand, EmployeePhotoDto>, ICommandHandler<RemoveMyPhotoCommand, bool>, IQueryHandler<GetMyPhotoQuery, EmployeePhotoFile>,
    ICommandHandler<UploadEmployeePhotoCommand, EmployeePhotoDto>, ICommandHandler<RemoveEmployeePhotoCommand, bool>,
    IQueryHandler<GetEmployeePhotoQuery, EmployeePhotoFile>
{
    public async Task<Result<EmployeePhotoDto>> Handle(UploadMyPhotoCommand command, CancellationToken cancellationToken) =>
        await access.MyEmployeeAsync(cancellationToken) is { } me ? await StoreAsync(me, command.Content, cancellationToken) : PhotoErrors.NoEmployee;

    public async Task<Result<bool>> Handle(RemoveMyPhotoCommand command, CancellationToken cancellationToken) =>
        await access.MyEmployeeAsync(cancellationToken) is { } me ? await RemoveAsync(me, null, cancellationToken) : PhotoErrors.NoEmployee;

    public async Task<Result<EmployeePhotoFile>> Handle(GetMyPhotoQuery query, CancellationToken cancellationToken) =>
        await access.MyEmployeeAsync(cancellationToken) is { } me ? await OpenAsync(me, cancellationToken) : PhotoErrors.NoPhoto;

    public async Task<Result<EmployeePhotoDto>> Handle(UploadEmployeePhotoCommand command, CancellationToken cancellationToken)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == command.EmployeeId, cancellationToken)) return CommonErrors.NotFound(nameof(Employee));
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Employee.Update, command.EmployeeId, cancellationToken)) return CommonErrors.Forbidden;
        return await StoreAsync(command.EmployeeId, command.Content, cancellationToken);
    }

    public async Task<Result<bool>> Handle(RemoveEmployeePhotoCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason)) return Error.Validation("reason", "Nhập lý do gỡ ảnh.");
        if (!await db.Employees.AnyAsync(e => e.Id == command.EmployeeId, cancellationToken)) return CommonErrors.NotFound(nameof(Employee));
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Employee.Update, command.EmployeeId, cancellationToken)) return CommonErrors.Forbidden;
        return await RemoveAsync(command.EmployeeId, command.Reason.Trim(), cancellationToken);
    }

    public async Task<Result<EmployeePhotoFile>> Handle(GetEmployeePhotoQuery query, CancellationToken cancellationToken)
    {
        var mine = await access.MyEmployeeAsync(cancellationToken) == query.EmployeeId;
        if (!mine && !await access.CanSeeEmployeeAsync(HumanResourcePermissions.Employee.Read, query.EmployeeId, cancellationToken)) return CommonErrors.Forbidden;
        return await OpenAsync(query.EmployeeId, cancellationToken);
    }

    private async Task<Result<EmployeePhotoDto>> StoreAsync(Guid employeeId, Stream content, CancellationToken cancellationToken)
    {
        // Đọc tối đa MaxBytes + 1 để biết tệp quá lớn mà không giữ cả tệp lớn trong bộ nhớ.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > EmployeePhoto.MaxBytes) return PhotoErrors.TooLarge;
        }
        if (buffer.Length == 0) return PhotoErrors.NotImage;
        var type = EmployeePhoto.DetectContentType(buffer.GetBuffer().AsSpan(0, (int)Math.Min(16, buffer.Length)));
        if (type is null) return PhotoErrors.NotImage;

        buffer.Position = 0;
        var stored = await files.PutAsync(access.CompanyId, buffer, cancellationToken);
        var current = await db.EmployeePhotos.Where(p => p.EmployeeId == employeeId && p.Status == EmployeePhotoStatus.Active).ToListAsync(cancellationToken);
        if (current.Count > 0)
        {
            // Lưu "đã thay" trước khi thêm ảnh mới: chỉ mục duy nhất có lọc (một ảnh Active) không biết thứ tự lệnh trong cùng một lần lưu.
            current.ForEach(p => p.Replace());
            await db.SaveChangesAsync(cancellationToken);
        }
        var photo = EmployeePhoto.Create(access.CompanyId, employeeId, stored.StorageKey, type, stored.SizeBytes);
        db.EmployeePhotos.Add(photo);
        await db.SaveChangesAsync(cancellationToken);
        return new EmployeePhotoDto(employeeId, photo.Id, photo.ContentType, photo.SizeBytes, photo.CreatedAt);
    }

    private async Task<Result<bool>> RemoveAsync(Guid employeeId, string? reason, CancellationToken cancellationToken)
    {
        var active = await db.EmployeePhotos.Where(p => p.EmployeeId == employeeId && p.Status == EmployeePhotoStatus.Active).ToListAsync(cancellationToken);
        if (active.Count == 0) return PhotoErrors.NoPhoto;
        active.ForEach(p => p.Remove(reason));
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<Result<EmployeePhotoFile>> OpenAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        var photo = await db.EmployeePhotos.AsNoTracking().Where(p => p.EmployeeId == employeeId && p.Status == EmployeePhotoStatus.Active)
            .OrderByDescending(p => p.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (photo is null) return PhotoErrors.NoPhoto;
        var stream = await files.OpenReadAsync(photo.StorageKey, cancellationToken);
        return stream is null ? PhotoErrors.NoPhoto : new EmployeePhotoFile(stream, photo.ContentType, photo.Id);
    }
}
