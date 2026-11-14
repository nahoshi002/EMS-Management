using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// Ảnh đại diện nhân viên (chốt 2026-11-14): tự tải áp dụng ngay, ảnh cũ giữ lịch sử (không xóa cứng); chỉ JPEG/PNG/WebP ≤ 2 MB theo chữ ký tệp; Nhân sự
/// có quyền sửa hồ sơ thay/gỡ (gỡ cần lý do); xem ảnh: chính nhân viên hoặc người xem được hồ sơ.
/// </summary>
public sealed class PhotoTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1];

    private readonly TestApp _app = new();

    private async Task<(Guid Employee, Guid User)> EmployeeWithAccountAsync(string code)
    {
        var employee = (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;
        var user = (await _app.Send(new CreateUserCommand(code.ToLowerInvariant(), "Employee", employee, null))).Value.Id;
        return (employee, user);
    }

    [Fact]
    public async Task Employee_uploads_own_photo_immediately_and_old_photos_are_kept_as_history()
    {
        var (employee, user) = await EmployeeWithAccountAsync("NV01");
        var admin = _app.User.UserId;
        _app.User.UserId = user;

        var first = await _app.Send(new UploadMyPhotoCommand(new MemoryStream(Png)));
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
        Assert.Equal("image/png", first.Value.ContentType);
        var second = await _app.Send(new UploadMyPhotoCommand(new MemoryStream(Jpeg)));
        var mine = (await _app.Send(new GetMyPhotoQuery())).Value;
        await using var mineContent = mine.Content;
        Assert.Equal((second.Value.PhotoId, "image/jpeg"), (mine.PhotoId, mine.ContentType));
        using (var copy = new MemoryStream()) { await mineContent.CopyToAsync(copy); Assert.Equal(Jpeg, copy.ToArray()); }

        var photos = await Photos(employee);
        Assert.Equal(EmployeePhotoStatus.Active, photos.Single(p => p.Id == second.Value.PhotoId).Status);
        Assert.Equal(EmployeePhotoStatus.Replaced, photos.Single(p => p.Id == first.Value.PhotoId).Status);

        // Không phải ảnh / quá 2 MB → lỗi trường.
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new UploadMyPhotoCommand(new MemoryStream("%PDF-1.7"u8.ToArray())))).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new UploadMyPhotoCommand(new MemoryStream(new byte[EmployeePhoto.MaxBytes + 1])))).Error.Code);

        Assert.True((await _app.Send(new RemoveMyPhotoCommand())).IsSuccess);
        Assert.Equal("HR_PHOTO_NOT_FOUND", (await _app.Send(new GetMyPhotoQuery())).Error.Code);
        Assert.Equal(2, (await Photos(employee)).Count(p => p.Status != EmployeePhotoStatus.Active)); // không xóa cứng
        _app.User.UserId = admin;
    }

    [Fact]
    public async Task Account_without_employee_cannot_upload_and_hr_can_replace_or_remove_with_reason()
    {
        var (employee, user) = await EmployeeWithAccountAsync("NV02");
        Assert.Equal("HR_PHOTO_NO_EMPLOYEE", (await _app.Send(new UploadMyPhotoCommand(new MemoryStream(Png)))).Error.Code); // người gọi mặc định không gắn nhân viên

        Assert.True((await _app.Send(new UploadEmployeePhotoCommand(employee, new MemoryStream(Png)))).IsSuccess);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new RemoveEmployeePhotoCommand(employee, " "))).Error.Code);
        Assert.True((await _app.Send(new RemoveEmployeePhotoCommand(employee, "Ảnh không rõ mặt"))).IsSuccess);
        Assert.Equal("Ảnh không rõ mặt", Assert.Single(await Photos(employee)).Note);

        // Người không có quyền xem hồ sơ không xem được ảnh của người khác; chính nhân viên vẫn xem được ảnh của mình.
        await _app.Send(new UploadEmployeePhotoCommand(employee, new MemoryStream(Png)));
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Read);
        Assert.Equal("ACCESS_DENIED", (await _app.Send(new GetEmployeePhotoQuery(employee))).Error.Code);
        _app.User.UserId = user;
        var own = await _app.Send(new GetEmployeePhotoQuery(employee));
        Assert.True(own.IsSuccess);
        await own.Value.Content.DisposeAsync();
    }

    private Task<List<EmployeePhoto>> Photos(Guid employee) =>
        _app.WithScope(sp => sp.GetRequiredService<IHumanResourceDbContext>().EmployeePhotos.AsNoTracking().Where(p => p.EmployeeId == employee).ToListAsync());

    public void Dispose() => _app.Dispose();
}
