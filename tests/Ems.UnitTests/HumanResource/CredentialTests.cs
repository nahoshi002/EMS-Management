using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Credentials;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Training.Application.Courses;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.HumanResource;

/// <summary>CER FR-CER-001..006, UAT-081..086, BR-CER-01, SQ09, AC06. Đồng hồ: 10/11/2026 10:00 giờ Việt Nam.</summary>
public sealed class CredentialTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _author, _unit, _nurse, _doctor, _employee, _employeeUser, _verifier;
    private CredentialTypeDto _license = null!, _bls = null!;

    private static readonly DateOnly Today = new(2026, 11, 10);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task SeedAsync()
    {
        _author = _app.User.UserId;
        _unit = (await _app.Send(new CreateDepartmentCommand("KCC", "Khoa Cấp cứu", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _unit);
        _nurse = (await _app.Send(new CreatePositionCommand(_unit, "DD", "Điều dưỡng", 5, null))).Value.Id;
        _doctor = (await _app.Send(new CreatePositionCommand(_unit, "BS", "Bác sĩ", 5, null))).Value.Id;
        _employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Trần Thị B", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_employee, _nurse, _unit, true, new DateOnly(2025, 1, 1), null));
        await _app.Send(new CreateAssignmentCommand(_employee, _doctor, _unit, false, new DateOnly(2025, 1, 1), null)); // kiêm nhiệm
        await _app.ApproveAsync("Employee", _employee);
        _employeeUser = (await _app.Send(new CreateUserCommand("nv01", "Employee", _employee, null))).Value.Id;
        _verifier = (await _app.Send(new CreateUserCommand("xm01", "Employee", null, null))).Value.Id;
        _license = (await _app.Send(new CreateCredentialTypeCommand("CCHN", "Chứng chỉ hành nghề", false))).Value;
        _bls = (await _app.Send(new CreateCredentialTypeCommand("BLS", "Hồi sinh tim phổi cơ bản", true))).Value;
    }

    private async Task<EmployeeCredentialViewDto> VerifyAsync(Guid id, string conclusion = "Verified")
    {
        var me = _app.User.UserId;
        _app.User.UserId = _verifier;
        var current = (await _app.Send(new GetCredentialQuery(id))).Value;
        var result = await _app.Send(new VerifyCredentialCommand(id, V(current.RowVersion), conclusion, "Đối chiếu bản gốc"));
        _app.User.UserId = me;
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<EmployeeCredentialViewDto> SubmittedAsync(Guid type, DateOnly from, DateOnly? to, bool noExpiry = false)
    {
        var created = await _app.Send(new CreateCredentialCommand(_employee, type, $"SO-{Guid.NewGuid():N}"[..12], "Sở Y tế", from, to, noExpiry, null));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        return (await _app.Send(new SubmitCredentialCommand(created.Value.Credential.Id, V(created.Value.RowVersion)))).Value;
    }

    // ---- FR-CER-001/002 (UAT-081/082, cases 14–15) ----

    [Fact]
    public async Task UAT081_UAT082_expiring_type_needs_valid_to_and_self_declared_record_locks_after_submit()
    {
        await SeedAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCredentialCommand(_employee, _bls.Id, "B1", "Hội Tim mạch", Today, null, false, null)))
            .Error.Type); // loại có hạn: thiếu ngày hết hạn
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateCredentialCommand(_employee, _bls.Id, "B1", "Hội Tim mạch", Today, null, true, null)))
            .Error.Type); // loại có hạn không được "không thời hạn"
        Assert.True((await _app.Send(new CreateCredentialCommand(_employee, _license.Id, "L1", "Sở Y tế", Today, null, true, null))).IsSuccess);
        Assert.Equal("CER_TYPE_INACTIVE", await DeactivatedTypeCodeAsync());

        // Nhân viên tự khai hồ sơ của mình (Employee_ID trống).
        _app.User.UserId = _employeeUser;
        var own = (await _app.Send(new CreateCredentialCommand(null, _bls.Id, "B2", "Hội Tim mạch", Today, Today.AddYears(2), false, null))).Value;
        Assert.Equal((_employee, "Draft"), (own.Credential.EmployeeId, own.Credential.VerificationStatus));
        var submitted = (await _app.Send(new SubmitCredentialCommand(own.Credential.Id, V(own.RowVersion)))).Value;
        Assert.Equal("Pending", submitted.Credential.VerificationStatus);
        Assert.Equal("CER_CREDENTIAL_LOCKED", (await _app.Send(new UpdateCredentialCommand(own.Credential.Id, V(submitted.RowVersion), "B3", "x", Today,
            Today.AddYears(1), false, null))).Error.Code);
    }

    private async Task<string> DeactivatedTypeCodeAsync()
    {
        var type = (await _app.Send(new CreateCredentialTypeCommand("CU", "Loại cũ", false))).Value;
        await _app.Send(new UpdateCredentialTypeCommand(type.Id, V(type.RowVersion), "Loại cũ", false, false));
        return (await _app.Send(new CreateCredentialCommand(_employee, type.Id, "C1", "x", Today, null, true, null))).Error.Code;
    }

    // ---- FR-CER-003 xác minh (UAT-083, case 16) ----

    [Fact]
    public async Task UAT083_verification_by_another_person_keeps_history_and_notifies()
    {
        await SeedAsync();
        _app.User.UserId = _employeeUser;
        var own = (await _app.Send(new CreateCredentialCommand(null, _bls.Id, "B2", "Hội Tim mạch", Today, Today.AddYears(2), false, null))).Value;
        own = (await _app.Send(new SubmitCredentialCommand(own.Credential.Id, V(own.RowVersion)))).Value;
        Assert.Equal("CER_SELF_VERIFY", (await _app.Send(new VerifyCredentialCommand(own.Credential.Id, V(own.RowVersion), "Verified", "Tự xác nhận"))).Error.Code);
        _app.User.UserId = _author;
        var byHr = await SubmittedAsync(_license.Id, Today, null, noExpiry: true);
        Assert.Equal("CER_SELF_VERIFY", (await _app.Send(new VerifyCredentialCommand(byHr.Credential.Id, V(byHr.RowVersion), "Verified", "x"))).Error.Code);

        var verified = await VerifyAsync(own.Credential.Id);
        Assert.Equal("Verified", verified.Credential.VerificationStatus);
        var changed = await VerifyAsync(own.Credential.Id, "Rejected"); // đổi kết luận
        Assert.Equal(("Rejected", 2), (changed.Credential.VerificationStatus, changed.History.Count));
        Assert.Equal(["Verified", "Rejected"], changed.History.Select(h => h.Conclusion));
        Assert.All(changed.History, h => Assert.Equal(_verifier, h.VerifierUserId));
        Assert.Equal(2, await _app.Eml(db => db.Notifications.CountAsync(n => n.SourceId == own.Credential.Id)));
    }

    // ---- FR-CER-005 gia hạn, nhắc hạn (UAT-085, cases 17, 20) ----

    [Fact]
    public async Task UAT085_renewal_links_previous_record_and_reminders_use_milestones_once()
    {
        await SeedAsync();
        var old = await VerifyAsync((await SubmittedAsync(_bls.Id, new DateOnly(2024, 12, 1), Today.AddDays(25))).Credential.Id);

        // Nhắc mốc 30 ngày (mốc nhỏ nhất đã tới); chạy lại không trùng.
        async Task<int> Remind() => await _app.WithScope(sp => sp.GetRequiredService<CredentialReminderService>().RunAsync(CancellationToken.None));
        Assert.Equal(1, await Remind()); // nhân viên (vai trò HR chưa có người)
        Assert.Equal(0, await Remind());

        // Danh sách sắp hết hạn kèm khóa học mở cùng loại (TRN).
        var course = await _app.Send(new CreateTrainingCourseCommand("BLS-2026", "Lớp BLS", _app.Clock.Now.AddDays(5), _app.Clock.Now.AddDays(6), null, null,
            null, null, _bls.Id));
        Assert.True(course.IsSuccess, course.IsFailure ? course.Error.Code + string.Join(";", (course.Error.FieldErrors ?? new Dictionary<string, string[]>()).Select(kv => kv.Key + "=" + string.Join(",", kv.Value))) : null);
        var expiring = Assert.Single((await _app.Send(new ListExpiringCredentialsQuery(60))).Value);
        Assert.Equal((old.Credential.Id, 25, false, "BLS-2026"), (expiring.CredentialId, expiring.DaysLeft, expiring.Renewed, Assert.Single(expiring.Courses).Code));

        var renewed = (await _app.Send(new RenewCredentialCommand(old.Credential.Id, "B-NEW", "Hội Tim mạch", Today.AddDays(20), Today.AddYears(2), false, null)))
            .Value;
        Assert.Equal((old.Credential.Id, "Draft"), (renewed.PreviousCredentialId, renewed.Credential.VerificationStatus));
        var oldAfter = (await _app.Send(new GetCredentialQuery(old.Credential.Id))).Value;
        Assert.Equal((renewed.Credential.Id, "Verified", old.Credential.Number), (oldAfter.RenewedCredentialId, oldAfter.Credential.VerificationStatus,
            oldAfter.Credential.Number)); // bản cũ giữ nguyên
        Assert.True(Assert.Single((await _app.Send(new ListExpiringCredentialsQuery(60))).Value).Renewed);
        Assert.Equal(ErrorType.Conflict, (await _app.Send(new RenewCredentialCommand(old.Credential.Id, "B-2", "x", Today, Today.AddYears(1), false, null)))
            .Error.Type); // mỗi hồ sơ chỉ gia hạn một lần
    }

    // ---- FR-CER-004/006 yêu cầu vị trí, ma trận (UAT-084/086, cases 18–19) ----

    [Fact]
    public async Task UAT084_UAT086_matrix_per_assignment_by_requirement_version_and_reference_date()
    {
        await SeedAsync();
        var v1 = (await _app.Send(new CreateRequirementVersionCommand(_nurse, [_license.Id], new DateOnly(2025, 1, 1)))).Value;
        Assert.Equal(ErrorType.Validation, (await _app.Send(new CreateRequirementVersionCommand(_nurse, [_license.Id, _bls.Id], new DateOnly(2025, 1, 1))))
            .Error.Type);
        var v2 = (await _app.Send(new CreateRequirementVersionCommand(_nurse, [_license.Id, _bls.Id], new DateOnly(2026, 6, 1)))).Value;
        Assert.Equal((1, 2), (v1.VersionNumber, v2.VersionNumber));
        var versions = (await _app.Send(new ListRequirementVersionsQuery(_nurse))).Value;
        Assert.Equal(new DateOnly(2026, 5, 31), versions.Single(v => v.VersionNumber == 1).EffectiveTo); // bản cũ kết thúc, không sửa nội dung
        await _app.Send(new CreateRequirementVersionCommand(_doctor, [_bls.Id], new DateOnly(2025, 1, 1)));

        var license = await SubmittedAsync(_license.Id, new DateOnly(2024, 1, 1), null, noExpiry: true);
        var bls = await SubmittedAsync(_bls.Id, new DateOnly(2025, 1, 1), new DateOnly(2026, 10, 31));

        // Hồ sơ chưa xác minh không tự đáp ứng (BR-CER-01, FR-CER-002).
        var matrix = (await _app.Send(new GetCompetencyMatrixQuery(Today, null))).Value;
        Assert.Equal(2, matrix.Rows.Count); // kiêm nhiệm tính riêng
        Assert.All(matrix.Rows, r => Assert.False(r.Qualified));
        Assert.Equal("Not_Verified", matrix.Rows.Single(r => r.PositionId == _nurse).Cells.Single(c => c.CredentialTypeId == _license.Id).Status);

        await VerifyAsync(license.Credential.Id);
        await VerifyAsync(bls.Credential.Id);
        matrix = (await _app.Send(new GetCompetencyMatrixQuery(Today, null))).Value;
        var nurse = matrix.Rows.Single(r => r.PositionId == _nurse);
        Assert.Equal((2, "Met", "Expired"), (nurse.RequirementVersion!.Value, nurse.Cells.Single(c => c.CredentialTypeId == _license.Id).Status,
            nurse.Cells.Single(c => c.CredentialTypeId == _bls.Id).Status));
        Assert.Equal("Expired", Assert.Single(matrix.Rows.Single(r => r.PositionId == _doctor).Cells).Status);

        // Ngày tham chiếu trong quá khứ dùng phiên bản cũ và hồ sơ còn hiệu lực lúc đó.
        var past = (await _app.Send(new GetCompetencyMatrixQuery(new DateOnly(2026, 3, 1), null))).Value;
        var pastNurse = past.Rows.Single(r => r.PositionId == _nurse);
        Assert.Equal((1, true), (pastNurse.RequirementVersion!.Value, pastNurse.Qualified));
        Assert.True(past.Rows.Single(r => r.PositionId == _doctor).Qualified);

        // Không quyền báo cáo (vd ADMIN) → 403.
        _app.Permissions.Denied.Add(HumanResourcePermissions.Credential.Report);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new GetCompetencyMatrixQuery(Today, null))).Error.Type);
    }

    public void Dispose() => _app.Dispose();
}
