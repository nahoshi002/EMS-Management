using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.HumanResource.Infrastructure.Identity;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OpenCvSharp;

namespace Ems.UnitTests.HumanResource;

/// <summary>
/// Xác thực CCCD (kế hoạch bước 6 – chủ dự án chốt 2026-12-06), ca C1–C7: đọc QR (app gửi chuỗi hoặc máy chủ đọc từ ảnh), lập đề nghị sửa thông tin
/// FR-HR-008 kèm ảnh hai mặt; Nhân sự duyệt → hồ sơ cập nhật + "Đã xác thực"; số CCCD/ảnh thẻ là dữ liệu hạn chế (FR-IAM-005).
/// Ảnh QR là dữ liệu giả tổng hợp (Fixtures/cccd-qr-test.png), không dùng ảnh thẻ thật.
/// </summary>
public sealed class IdentityCheckTests : IDisposable
{
    private const string FixtureQr = "001090000001||Nguyễn Văn Thử|01051990|Nam|Số 1 Đường Thử, Phường A, Thành phố B|15082021";

    private static byte[] QrImage => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "HumanResource", "Fixtures", "cccd-qr-test.png"));

    /// <summary>Ảnh JPEG trơn (không có QR) – như ảnh chụp mờ/thẻ không đọc được mã.</summary>
    private static byte[] Blank()
    {
        using var image = new Mat(300, 480, MatType.CV_8UC3, new Scalar(180, 190, 200));
        return image.ImEncode(".jpg");
    }

    private static OpenCvIdentityImageTools Tools() => new(NullLogger<OpenCvIdentityImageTools>.Instance);

    // ---- C1: tách chuỗi QR ----

    [Fact]
    public void C1_parses_chip_card_qr_with_empty_old_number()
    {
        var data = CccdQrParser.Parse(FixtureQr).Value;
        Assert.Equal(("001090000001", null, "Nguyễn Văn Thử", new DateOnly(1990, 5, 1), "Nam", new DateOnly(2021, 8, 15)),
            (data.Number, data.OldNumber, data.Name, data.BirthDate, data.Sex, data.IssueDate));
        Assert.Equal(FixtureQr, data.Raw); // giữ chuỗi gốc
    }

    [Fact]
    public void C1_parses_2024_card_with_extra_fields_and_empty_issue_date()
    {
        var data = CccdQrParser.Parse("001090000002|123456789|TRẦN THỊ B|31121985|Nữ||  |thêm1|thêm2").Value;
        Assert.Equal(("123456789", null, null), (data.OldNumber, data.Address, data.IssueDate));
        Assert.Equal(new DateOnly(1985, 12, 31), data.BirthDate);
    }

    [Theory]
    [InlineData(null, "Mã QR không đúng định dạng CCCD (thiếu trường).")]
    [InlineData("001090000001|x|Tên|01011990|Nam|Địa chỉ", "Mã QR không đúng định dạng CCCD (thiếu trường).")] // 6 trường
    [InlineData("001090000001||  |01011990|Nam||", "Mã QR không đúng định dạng CCCD (thiếu trường).")] // thiếu họ tên
    [InlineData("00109000000||Tên|01011990|Nam||", "Số CCCD trong mã QR phải gồm 12 chữ số.")]
    [InlineData("00109000000A||Tên|01011990|Nam||", "Số CCCD trong mã QR phải gồm 12 chữ số.")]
    [InlineData("001090000001||Tên|31021990|Nam||", "Ngày trong mã QR CCCD không hợp lệ (ddMMyyyy).")]
    [InlineData("001090000001||Tên|01011990|Nam||2021-08-15", "Ngày trong mã QR CCCD không hợp lệ (ddMMyyyy).")]
    public void C1_rejects_malformed_qr_with_clear_error(string? raw, string message)
    {
        var result = CccdQrParser.Parse(raw);
        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal(message, result.Error.Message);
    }

    // ---- Đọc QR bằng OpenCV ----

    [Fact]
    public void Server_decodes_qr_from_image_with_vietnamese_name()
    {
        Assert.Equal(FixtureQr, Tools().DecodeQr(QrImage));
    }

    [Fact]
    public void Server_decodes_qr_from_rotated_photo()
    {
        using var image = Cv2.ImDecode(QrImage, ImreadModes.Color);
        using var rotated = new Mat();
        Cv2.Rotate(image, rotated, RotateFlags.Rotate90Clockwise);
        Assert.Equal(FixtureQr, Tools().DecodeQr(rotated.ImEncode(".jpg")));
    }

    [Fact]
    public void Image_without_qr_or_not_an_image_returns_null()
    {
        Assert.Null(Tools().DecodeQr(Blank()));
        Assert.Null(Tools().DecodeQr("không phải ảnh"u8.ToArray()));
        Assert.Null(Tools().DecodeQr([]));
    }

    [Fact]
    public void Latin1_misread_utf8_is_repaired_and_plain_text_kept()
    {
        var misread = System.Text.Encoding.Latin1.GetString(System.Text.Encoding.UTF8.GetBytes("Nguyễn Văn Thử"));
        Assert.Equal("Nguyễn Văn Thử", OpenCvIdentityImageTools.Utf8(misread));
        Assert.Equal("Nguyen Van A", OpenCvIdentityImageTools.Utf8("Nguyen Van A"));
        Assert.Equal("Ä", OpenCvIdentityImageTools.Utf8("Ä")); // không phải UTF-8 hợp lệ → giữ nguyên
    }

    [Fact]
    public void Combine_stacks_both_sides_into_one_jpeg()
    {
        var combined = Tools().Combine(Blank(), QrImage);
        using var image = Cv2.ImDecode(combined, ImreadModes.Color);
        Assert.Equal(1200, image.Width);
        Assert.Equal(750 + 1200, image.Height); // 480×300 → 1200×750; 558×558 → 1200×1200
        Assert.Equal("image/jpeg", IdentityCheckHandlers.ImageType(combined));
    }

    // ---- Miền: khác biệt, máy trạng thái ----

    [Fact]
    public void C3_differences_compare_number_name_case_insensitive_and_birth_date()
    {
        var data = CccdQrParser.Parse("001090000009||NGUYỄN VĂN A|02011990|Nam||").Value;
        var check = EmployeeIdentityCheck.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), EmployeeIdentityCheckSource.App_Scan, data, "f", "b");
        var differences = check.Differences("001090000001", "Nguyễn Văn A", new DateOnly(1990, 1, 2));
        Assert.Equal([new IdentityDifference("IdentityNumber", "001090000001", "001090000009")], differences);
        Assert.Equal(3, check.Differences(null, "Lê C", null).Count);

        var none = EmployeeIdentityCheck.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), EmployeeIdentityCheckSource.App_Scan, null, "f", "b");
        Assert.Equal(EmployeeIdentityCheckSource.None, none.Source); // C2: không đọc được QR
        Assert.Empty(none.Differences("001090000001", "Nguyễn Văn A", null));
    }

    [Fact]
    public void State_machine_allows_pending_to_verified_or_cancelled_only()
    {
        var verified = EmployeeIdentityCheck.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), EmployeeIdentityCheckSource.None, null, "f", "b");
        var at = new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);
        verified.Verify(at);
        Assert.Equal((EmployeeIdentityCheckStatus.Verified, at), (verified.Status, verified.VerifiedAt));
        Assert.Throws<DomainException>(() => verified.Cancel());
        Assert.Throws<DomainException>(() => verified.Verify(at));

        var cancelled = EmployeeIdentityCheck.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), EmployeeIdentityCheckSource.None, null, "f", "b");
        cancelled.Cancel();
        Assert.Throws<DomainException>(() => cancelled.Verify(at));
    }

    // ---- Luồng use case (C2–C7) ----

    // Chứng từ là ảnh ghép hai mặt (vài trăm KB); giới hạn tệp DOC thật 25 MB, TestApp mặc định chỉ 64 KB → nâng cho lớp này.
    private readonly TestApp _app = new(configure: services =>
        services.Configure<Ems.Modules.Documents.Application.DocumentOptions>(o => o.MaxFileSizeBytes = 2 * 1024 * 1024));
    private Guid _hr, _approver, _employee, _employeeUser, _other;

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _hr = _app.User.UserId;
        var unit = (await _app.Send(new CreateDepartmentCommand("KKB", "Khoa Khám bệnh", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", unit);
        var position = (await _app.Send(new CreatePositionCommand(unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn Văn A", new DateOnly(1990, 1, 2), "a@nah.vn", "0901234567", "001090000001",
            null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_employee, position, unit, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", _employee);
        _employeeUser = (await _app.Send(new CreateUserCommand("nv01", "Employee", _employee, null))).Value.Id;
        _other = (await _app.Send(new CreateUserCommand("khac01", "Employee", null, null))).Value.Id;
        _approver = await _app.Sec(async db =>
        {
            var user = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyet-cccd", Ems.Modules.Security.Domain.UserType.Service, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        var definition = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowDefinitionCommand("QT-CCCD", "Duyệt sửa thông tin",
            "Employee_Change_Request"))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""";
        var draft = (await _app.Send(new Ems.Modules.Platform.Application.Definitions.CreateWorkflowVersionCommand(definition.Id, json,
            _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new Ems.Modules.Platform.Application.Definitions.ActivateWorkflowVersionCommand(draft.Id, V(draft.RowVersion)));
    }

    private async Task Approve(Guid instanceId)
    {
        var me = _app.User.UserId;
        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instanceId && t.Status == WorkflowTaskStatus.Pending));
        _app.User.UserId = _approver;
        Assert.True((await _app.Send(new Ems.Modules.Platform.Application.Tasks.DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null)))
            .IsSuccess);
        _app.User.UserId = me;
        await _app.RunWorkflowOutboxAsync();
    }

    private Task<EmployeeIdentityCheck> CheckAsync(Guid requestId) =>
        _app.Hr(db => db.EmployeeIdentityChecks.SingleAsync(c => c.EmployeeChangeRequestId == requestId));

    [Fact]
    public async Task C3_C5_qr_read_from_photo_lists_differences_and_approval_updates_profile_and_verifies()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var result = await _app.Send(new SubmitIdentityCheckCommand(null, Blank(), QrImage, true, null));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var view = result.Value;
        Assert.Equal(("Image", true, "001090000001", "Pending"), (view.Source, view.QrRead, view.Number, view.Status));
        Assert.Equal(["Name", "BirthDate"], view.Differences.Select(d => d.Field)); // số CCCD trùng hồ sơ
        Assert.Equal([("BirthDate", "1990-01-02", "1990-05-01"), ("Name", "Nguyễn Văn A", "Nguyễn Văn Thử")],
            view.Request.Items.Select(i => (i.Field, i.OldValue, i.NewValue)).OrderBy(i => i.Field));
        Assert.True(view.CanViewImages); // chính nhân viên
        Assert.Equal("cccd.jpg", view.Request.EvidenceFileName);
        Assert.True(view.Request.IdentityCheck);

        // Chỉ một đề nghị mở cùng lúc.
        Assert.Equal("HR_CHANGE_REQUEST_OPEN", (await _app.Send(new SubmitIdentityCheckCommand(null, Blank(), Blank(), true, null))).Error.Code);

        var submitted = (await _app.Send(new SubmitMyChangeRequestCommand(view.ChangeRequestId))).Value;
        Assert.Equal("Nguyễn Văn A", (await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee))).Name); // chưa duyệt: hồ sơ giữ nguyên
        Assert.Equal(EmployeeIdentityCheckStatus.Pending, (await CheckAsync(view.ChangeRequestId)).Status);

        await Approve(submitted.Id);
        var employee = await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee));
        Assert.Equal(("Nguyễn Văn Thử", new DateOnly(1990, 5, 1)), (employee.Name, employee.BirthDate));
        var check = await CheckAsync(view.ChangeRequestId);
        Assert.Equal(EmployeeIdentityCheckStatus.Verified, check.Status);
        Assert.Equal(_app.Clock.GetUtcNow(), check.VerifiedAt);
        Assert.Empty((await _app.Send(new GetIdentityCheckQuery(view.ChangeRequestId))).Value.Differences); // hồ sơ đã khớp thẻ
    }

    [Fact]
    public async Task C2_photo_without_qr_still_creates_request_for_manual_check_and_cancel_cancels_check()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var view = (await _app.Send(new SubmitIdentityCheckCommand(null, Blank(), Blank(), true, "Bổ sung ảnh CCCD"))).Value;
        Assert.Equal(("None", false, null), (view.Source, view.QrRead, view.Number));
        Assert.Empty(view.Request.Items); // không đổi trường nào – chỉ xác thực thẻ
        Assert.Empty(view.Differences);
        Assert.Equal("Bổ sung ảnh CCCD", view.Request.Request.Reason);

        var cancelled = (await _app.Send(new CancelMyChangeRequestCommand(view.ChangeRequestId, V(view.Request.RowVersion)))).Value;
        Assert.Equal("Cancelled", cancelled.Request.Status);
        Assert.Equal(EmployeeIdentityCheckStatus.Cancelled, (await CheckAsync(view.ChangeRequestId)).Status);

        // Không có chỗ khác (chỉ xác thực) → duyệt xong hồ sơ không đổi, lần xác thực "Đã xác thực".
        var again = (await _app.Send(new SubmitIdentityCheckCommand(null, Blank(), Blank(), true, null))).Value;
        await Approve((await _app.Send(new SubmitMyChangeRequestCommand(again.ChangeRequestId))).Value.Id);
        Assert.Equal(EmployeeIdentityCheckStatus.Verified, (await CheckAsync(again.ChangeRequestId)).Status);
        Assert.Equal("Nguyễn Văn A", (await _app.Hr(db => db.Employees.SingleAsync(e => e.Id == _employee))).Name);
    }

    [Fact]
    public async Task C1_C3_qr_from_app_is_used_and_invalid_app_qr_is_rejected_and_update_profile_off_keeps_items_empty()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var invalid = await _app.Send(new SubmitIdentityCheckCommand("không phải CCCD", Blank(), Blank(), true, null));
        Assert.Equal(ErrorType.Validation, invalid.Error.Type);

        var view = (await _app.Send(new SubmitIdentityCheckCommand("001090000009||NGUYỄN VĂN A|02011990|Nam|Huế|01012022", Blank(), QrImage, false,
            null))).Value;
        Assert.Equal(("App_Scan", "001090000009", "Huế"), (view.Source, view.Number, view.Address)); // chuỗi app ưu tiên hơn QR trong ảnh
        Assert.Equal(["IdentityNumber"], view.Differences.Select(d => d.Field)); // họ tên in hoa không coi là khác
        Assert.Empty(view.Request.Items); // updateProfile = false: chỉ xác thực, Nhân sự thấy chỗ khác để xử lý
    }

    [Fact]
    public async Task C4_missing_or_non_image_photo_is_rejected()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        Assert.Equal("IDENTITY_PHOTOS_REQUIRED", (await _app.Send(new SubmitIdentityCheckCommand(null, [], Blank(), true, null))).Error.Code);
        Assert.Equal("IDENTITY_PHOTOS_REQUIRED", (await _app.Send(new SubmitIdentityCheckCommand(null, Blank(), "%PDF-1.4"u8.ToArray(), true, null))).Error.Code);
        Assert.False(await _app.Hr(db => db.EmployeeChangeRequests.AnyAsync()));
    }

    [Fact]
    public async Task C6_without_identity_permission_number_is_masked_and_photos_forbidden_with_permission_each_view_is_logged()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var view = (await _app.Send(new SubmitIdentityCheckCommand("001090000009||Nguyễn Văn A|02011990|Nam|Huế|01012022", Blank(), QrImage, true,
            null))).Value;
        Assert.Equal("image/jpeg", (await _app.Send(new GetIdentityCheckImageQuery(view.ChangeRequestId, false))).Value.ContentType);
        Assert.Equal("image/png", (await _app.Send(new GetIdentityCheckImageQuery(view.ChangeRequestId, true))).Value.ContentType);
        Assert.False(await _app.Hr(db => db.AuditLogs.AnyAsync(l => l.Action.StartsWith("View_Identity")))); // chủ thẻ xem: không cần ghi

        _app.User.UserId = _hr;
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Identity);
        var masked = (await _app.Send(new GetIdentityCheckQuery(view.ChangeRequestId))).Value;
        Assert.Equal(("••••••", "••••••", false), (masked.Number, masked.Address, masked.CanViewImages));
        var difference = Assert.Single(masked.Differences);
        Assert.Equal(("IdentityNumber", "••••••", "••••••"), (difference.Field, difference.ProfileValue, difference.CardValue));
        Assert.Equal(("••••••", "••••••"), (masked.Request.Items[0].OldValue, masked.Request.Items[0].NewValue));
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetIdentityCheckImageQuery(view.ChangeRequestId, false))).Error.Type);

        _app.Permissions.Denied.Clear();
        var full = (await _app.Send(new GetIdentityCheckQuery(view.ChangeRequestId))).Value;
        Assert.Equal(("001090000009", true), (full.Number, full.CanViewImages));
        Assert.True((await _app.Send(new GetIdentityCheckImageQuery(view.ChangeRequestId, true))).IsSuccess);
        Assert.True(await _app.Hr(db => db.AuditLogs.AnyAsync(l => l.Action == "View_Identity_Back" && l.ResourceId == view.Id && l.ActorUserId == _hr)));
    }

    [Fact]
    public async Task C7_account_without_linked_employee_cannot_submit_and_unknown_request_is_not_found()
    {
        await SeedAsync();
        _app.User.UserId = _other;
        Assert.Equal("HR_NO_LINKED_EMPLOYEE", (await _app.Send(new SubmitIdentityCheckCommand(null, Blank(), Blank(), true, null))).Error.Code);
        Assert.Equal("IDENTITY_CHECK_NOT_FOUND", (await _app.Send(new GetIdentityCheckQuery(Guid.NewGuid()))).Error.Code);
    }

    public void Dispose() => _app.Dispose();
}
