using System.Text;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Application;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Asset.Application.Certificates;
using Ems.Modules.Asset.Application.Eligibility;
using Ems.Modules.Asset.Application.Reports;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Exports;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.Modules.Security.Application.Users;
using Ems.BuildingBlocks.Application.Paging;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Asset;

/// <summary>AST (FR-AST-001..008) và EQC (FR-EQC-001..010) qua pipeline thật; UAT-X-004..008 (tài liệu 05). Đồng hồ: 10/11/2026 10:00 giờ VN.</summary>
public sealed class AssetUseCaseTests : IDisposable
{
    private readonly TestApp _app = new();
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private int _documents;

    private static DateTimeOffset At(int day, int hour) => new(2026, 11, day, hour, 0, 0, Vn);

    private static byte[] V(string rowVersion) => Convert.FromBase64String(rowVersion);

    private async Task<Guid> NewType(string code = "MTH") => (await _app.Send(new CreateEquipmentTypeCommand(code, "Máy thở"))).Value.Id;

    private async Task<Guid> NewEquipment(Guid type, string code = "TB01", string? serial = null, bool approve = true)
    {
        var id = (await _app.Send(new CreateEquipmentCommand(type, code, $"Thiết bị {code}", "M1", serial))).Value.Id;
        if (approve) await _app.ApproveAsync("Equipment", id);
        return id;
    }

    private Task<Result<EquipmentRequirementDto>> Require(Guid type, EquipmentRequirementKind kind = EquipmentRequirementKind.Calibration,
        bool required = true, DateOnly? from = null) =>
        _app.Send(new CreateEquipmentRequirementCommand(type, null, kind, "Toàn dải đo", required, ExpiryRequired: true,
            from ?? new DateOnly(2026, 1, 1), null, "Quy định kiểm định thiết bị y tế"));

    private async Task<Guid> NewFileVersion()
    {
        var code = $"BB{++_documents}";
        var document = (await _app.Send(new CreateDocumentCommand(code, "Giấy chứng nhận", "Bang_Chung", "Noi_Bo"))).Value.Id;
        return (await _app.Send(new UploadDocumentVersionCommand(document, "giay.pdf", new MemoryStream(Encoding.UTF8.GetBytes("%PDF- " + code)),
            null, null))).Value.Id;
    }

    private static CertificateContent Content(DateOnly from, DateOnly? to, EquipmentCertificateKind kind = EquipmentCertificateKind.Calibration,
        string number = "HC-01") =>
        new(kind, number, "Trung tâm đo lường", from, from, EquipmentCertificateTimeBasis.Date_Only, from, to, null, null, NoExpiry: false);

    private async Task<EquipmentCertificateDto> DraftCertificate(Guid equipment, DateOnly from, DateOnly? to,
        EquipmentCertificateKind kind = EquipmentCertificateKind.Calibration, bool withEvidence = true)
    {
        var certificate = (await _app.Send(new CreateEquipmentCertificateCommand(equipment, null, Content(from, to, kind)))).Value;
        if (!withEvidence) return certificate;
        await _app.Send(new AddCertificateScopeCommand(certificate.Id, "Thể tích khí lưu thông", "50–2000", "mL", "Đạt"));
        await _app.Send(new AddCertificateDocumentCommand(certificate.Id, await NewFileVersion()));
        return await Certificate(certificate.Id);
    }

    private async Task<EquipmentCertificateDto> Certificate(Guid id) => (await _app.Send(new GetEquipmentCertificateQuery(id))).Value.Certificate;

    private async Task<Result<EquipmentCertificateDto>> Verify(Guid id, EquipmentCertificateVerificationStatus status = EquipmentCertificateVerificationStatus.Verified,
        EquipmentCertificateAcceptanceResult acceptance = EquipmentCertificateAcceptanceResult.Accepted) =>
        await _app.Send(new VerifyEquipmentCertificateCommand(id, V((await Certificate(id)).RowVersion), status, acceptance, "Đúng thiết bị, đúng phạm vi"));

    /// <summary>Giấy đã xác minh đạt, được chấp nhận và phê duyệt nội bộ (Active).</summary>
    private async Task<Guid> ActiveCertificate(Guid equipment, DateOnly from, DateOnly? to, EquipmentCertificateKind kind = EquipmentCertificateKind.Calibration)
    {
        var certificate = await DraftCertificate(equipment, from, to, kind);
        Assert.True((await Verify(certificate.Id)).IsSuccess);
        await _app.ApproveAsync("Equipment_Certificate", certificate.Id);
        return certificate.Id;
    }

    private async Task<Guid> ReadyEquipment(string code = "TB01", Guid? type = null)
    {
        type ??= await NewType();
        await Require(type.Value);
        var equipment = await NewEquipment(type.Value, code);
        await ActiveCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        return equipment;
    }

    private Task<Guid> NewUser(string login, Guid? employee = null) => _app.Sec(async db =>
    {
        var user = User.Create(_app.User.CompanyId, login, employee is null ? UserType.Service : UserType.Employee, employee, null);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    });

    private async Task<Guid> NewDepartment(string code, Guid? manager = null)
    {
        var id = (await _app.Send(new CreateDepartmentCommand(code, $"Khoa {code}", null, null, new DateOnly(2020, 1, 1), null, manager))).Value.Id;
        await _app.ApproveAsync("Department", id);
        return id;
    }

    private async Task<Guid> NewEmployee(string code) =>
        (await _app.Send(new CreateEmployeeCommand(code, $"Nhân viên {code}", null, null, null, null, null))).Value.Id;

    private async Task<EquipmentDto> Equipment(Guid id) => (await _app.Send(new GetEquipmentQuery(id))).Value;

    private Task<List<EquipmentEligibilityLog>> Logs(Guid equipment) =>
        _app.Asset(db => db.EquipmentEligibilityLogs.Where(l => l.EquipmentId == equipment).OrderBy(l => l.EvaluatedAt).ToListAsync());

    // ---- AST ----

    [Fact]
    public async Task FR_AST_001_code_is_unique_and_duplicate_serial_is_checked_before_create()
    {
        var type = await NewType();
        await _app.Send(new CreateEquipmentCommand(type, "TB01", "Máy 1", "M1", "SN-1"));

        Assert.Equal("EQUIPMENT_DUPLICATE_CODE", (await _app.Send(new CreateEquipmentCommand(type, "TB01", "Máy 2", "M1", "SN-2"))).Error.Code);
        Assert.Equal("AST_EQUIPMENT_SERIAL_DUPLICATE", (await _app.Send(new CreateEquipmentCommand(type, "TB02", "Máy 2", "M1", "SN-1"))).Error.Code);
        Assert.True((await _app.Send(new CreateEquipmentCommand(type, "TB03", "Máy 3", "M2", "SN-1"))).IsSuccess); // model khác
    }

    [Fact]
    public async Task API_AST_05_approval_activates_equipment_and_locks_identity_fields()
    {
        var type = await NewType();
        var id = await NewEquipment(type, approve: false);
        Assert.Equal("Draft", (await Equipment(id)).LifecycleStatus);

        await _app.ApproveAsync("Equipment", id);
        var active = await Equipment(id);
        Assert.Equal("Active", active.LifecycleStatus);

        var renamed = await _app.Send(new UpdateEquipmentCommand(id, V(active.RowVersion), type, "TB01", "Tên mới", "M1", "SN-9"));
        Assert.True(renamed.IsSuccess);
        var recoded = await _app.Send(new UpdateEquipmentCommand(id, V(renamed.Value.RowVersion), type, "TB99", "Tên mới", "M1", "SN-9"));
        Assert.Equal("AST_EQUIPMENT_IDENTITY_LOCKED", recoded.Error.Code);
    }

    [Fact]
    public async Task FR_AST_002_receiver_confirms_and_holder_is_traceable_at_a_point_in_time()
    {
        var equipment = await NewEquipment(await NewType());
        var employee = await NewEmployee("NV01");
        var unit = await NewDepartment("KN");
        var assignment = (await _app.Send(new CreateEquipmentAssignmentCommand(equipment, employee, unit, At(10, 8), null))).Value;

        // Chưa xác nhận: chưa phải người giữ.
        Assert.Empty((await _app.Send(new ListEquipmentAssignmentsQuery(equipment, At(10, 9)))).Value);

        _app.User.UserId = await NewUser("other");
        Assert.Equal("AST_ASSIGNMENT_NOT_RECEIVER",
            (await _app.Send(new AcceptEquipmentAssignmentCommand(assignment.Id, V(assignment.RowVersion)))).Error.Code);

        _app.User.UserId = await NewUser("receiver", employee);
        Assert.True((await _app.Send(new AcceptEquipmentAssignmentCommand(assignment.Id, V(assignment.RowVersion)))).IsSuccess);

        var holder = Assert.Single((await _app.Send(new ListEquipmentAssignmentsQuery(equipment, At(10, 9)))).Value);
        Assert.Equal(employee, holder.EmployeeId);
        Assert.Empty((await _app.Send(new ListEquipmentAssignmentsQuery(equipment, At(10, 7)))).Value);
    }

    [Fact]
    public async Task FR_AST_002_department_assignment_is_confirmed_by_unit_manager()
    {
        var equipment = await NewEquipment(await NewType());
        var manager = await NewEmployee("QL01");
        var unit = await NewDepartment("KN", manager);
        var assignment = (await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(10, 8), null))).Value;

        _app.User.UserId = await NewUser("manager", manager);
        Assert.Equal("Active", (await _app.Send(new AcceptEquipmentAssignmentCommand(assignment.Id, V(assignment.RowVersion)))).Value.Status);
    }

    [Fact]
    public async Task FR_AST_003_two_assignments_cannot_overlap_and_loan_return_frees_the_slot()
    {
        var equipment = await NewEquipment(await NewType());
        var unit = await NewDepartment("KN");
        var loan = (await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(1, 8), At(5, 8)))).Value;

        var overlap = await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(4, 8), null));
        Assert.Equal("AST_ASSIGNMENT_OVERLAP", overlap.Error.Code);
        Assert.True((await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(5, 8), null))).IsSuccess); // nối tiếp [đầu, cuối)

        // Hủy biên bản chưa xác nhận để không chiếm khoảng.
        Assert.Equal("Cancelled", (await _app.Send(new CancelEquipmentAssignmentCommand(loan.Id, V(loan.RowVersion)))).Value.Status);
        Assert.True((await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(2, 8), At(3, 8)))).IsSuccess);
    }

    [Fact]
    public async Task NAH_M05_draft_or_faulty_equipment_cannot_be_assigned()
    {
        var type = await NewType();
        var unit = await NewDepartment("KN");
        var draft = await NewEquipment(type, "TB01", approve: false);
        Assert.Equal("AST_EQUIPMENT_NOT_ACTIVE", (await _app.Send(new CreateEquipmentAssignmentCommand(draft, null, unit, At(10, 8), null))).Error.Code);

        var faulty = await NewEquipment(type, "TB02");
        await _app.Send(new CreateMaintenanceRequestCommand(faulty, MaintenanceRequestType.Breakdown, null));
        Assert.Equal("AST_EQUIPMENT_NOT_OPERATIONAL", (await _app.Send(new CreateEquipmentAssignmentCommand(faulty, null, unit, At(10, 8), null))).Error.Code);
    }

    [Fact]
    public async Task FR_AST_005_breakdown_keeps_equipment_stopped_until_restore_is_confirmed()
    {
        var equipment = await NewEquipment(await NewType());
        var report = (await _app.Send(new CreateMaintenanceRequestCommand(equipment, MaintenanceRequestType.Breakdown, null))).Value;
        Assert.Equal("Faulty", (await Equipment(equipment)).TechnicalStatus);

        // Không khôi phục tay khi báo hỏng chưa xử lý.
        var manual = await _app.Send(new ChangeTechnicalStatusCommand(equipment, V((await Equipment(equipment)).RowVersion), EquipmentTechnicalStatus.Operational));
        Assert.Equal("AST_EQUIPMENT_HAS_OPEN_MAINTENANCE", manual.Error.Code);

        var started = (await _app.Send(new StartMaintenanceRequestCommand(report.Id, V(report.RowVersion)))).Value;
        Assert.Equal("Under_Maintenance", (await Equipment(equipment)).TechnicalStatus);

        var notRestored = (await _app.Send(new CompleteMaintenanceRequestCommand(started.Id, V(started.RowVersion), "Thay van, chờ kiểm tra lại", 1_500_000m,
            Restored: false))).Value;
        Assert.Equal("Completed", notRestored.Status);
        Assert.Equal("Faulty", (await Equipment(equipment)).TechnicalStatus);

        var restore = await _app.Send(new ChangeTechnicalStatusCommand(equipment, V((await Equipment(equipment)).RowVersion), EquipmentTechnicalStatus.Operational));
        Assert.Equal("Operational", restore.Value.TechnicalStatus);
    }

    [Fact]
    public async Task FR_AST_004_preventive_needs_due_date_and_completion_needs_result()
    {
        var equipment = await NewEquipment(await NewType());
        Assert.Equal("AST_MAINTENANCE_DUE_DATE_REQUIRED",
            (await _app.Send(new CreateMaintenanceRequestCommand(equipment, MaintenanceRequestType.Preventive, null))).Error.Code);

        var plan = (await _app.Send(new CreateMaintenanceRequestCommand(equipment, MaintenanceRequestType.Preventive, new DateOnly(2026, 11, 20)))).Value;
        Assert.Equal("Operational", (await Equipment(equipment)).TechnicalStatus); // lập kế hoạch không dừng máy
        var started = (await _app.Send(new StartMaintenanceRequestCommand(plan.Id, V(plan.RowVersion)))).Value;

        Assert.False((await _app.Send(new CompleteMaintenanceRequestCommand(started.Id, V(started.RowVersion), " ", null, true))).IsSuccess);
        var done = await _app.Send(new CompleteMaintenanceRequestCommand(started.Id, V(started.RowVersion), "Vệ sinh, hiệu chỉnh", 200_000m, true));
        Assert.Equal("Completed", done.Value.Status);
        Assert.Equal("Operational", (await Equipment(equipment)).TechnicalStatus);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Maintenance_Request" && a.Action == "Complete")));
    }

    [Fact]
    public async Task Maintenance_list_open_only_matches_dashboard_tile_and_flags_overdue_with_equipment_names()
    {
        var type = await NewType();
        var first = await NewEquipment(type, "TB01");
        var second = await NewEquipment(type, "TB02");
        _app.Clock.Now = At(20, 9);
        var overdue = (await _app.Send(new CreateMaintenanceRequestCommand(first, MaintenanceRequestType.Preventive, new DateOnly(2026, 11, 19)))).Value;
        await _app.Send(new CreateMaintenanceRequestCommand(second, MaintenanceRequestType.Breakdown, null));
        var done = (await _app.Send(new CreateMaintenanceRequestCommand(second, MaintenanceRequestType.Preventive, new DateOnly(2026, 12, 1)))).Value;
        await _app.Send(new CancelMaintenanceRequestCommand(done.Id, V(done.RowVersion)));

        var open = (await _app.Send(new ListAllMaintenanceRequestsQuery(new PageRequest(), OpenOnly: true))).Value;
        Assert.Equal(2, open.TotalCount); // đã hủy không tính
        var tile = (await _app.Send(new GetMyDashboardQuery())).Value.Widgets.Single(w => w.Key == "AST.Maintenance_Open");
        Assert.Equal(tile.Value, open.TotalCount);
        Assert.Equal("/ast/maintenance?Open_Only=true", tile.Link);

        var late = Assert.Single((await _app.Send(new ListAllMaintenanceRequestsQuery(new PageRequest(), OverdueOnly: true))).Value.Items);
        Assert.Equal(overdue.Id, late.Request.Id);
        Assert.True(late.Overdue);
        Assert.Equal("TB01", late.EquipmentCode);
        Assert.Equal("Thiết bị TB01", late.EquipmentName);

        Assert.Equal(2, (await _app.Send(new ListAllMaintenanceRequestsQuery(new PageRequest(), Search: "TB02"))).Value.TotalCount); // TB02: báo hỏng + đã hủy
        Assert.Equal(1, (await _app.Send(new ListAllMaintenanceRequestsQuery(new PageRequest(), Status: MaintenanceRequestStatus.Cancelled))).Value.TotalCount);

        _app.Permissions.Denied.Add(AssetPermissions.Equipment.Read);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new ListAllMaintenanceRequestsQuery(new PageRequest()))).Error.Type);
    }

    // ---- Đặt lịch, bắt đầu, đánh giá (SQ06) ----

    [Fact]
    public async Task API_AST_07_booking_is_saved_only_when_eligible_and_evidence_is_logged()
    {
        var equipment = await ReadyEquipment();

        var decision = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value;

        Assert.True(decision.Eligibility.IsEligible);
        Assert.NotNull(decision.Booking);
        var log = Assert.Single(await Logs(equipment));
        Assert.Equal(decision.Booking!.Id, log.EquipmentBookingId);
        Assert.Contains("HC-01", log.EvidenceSnapshot);
    }

    [Fact]
    public async Task My_bookings_list_only_my_open_bookings_with_equipment_name()
    {
        var equipment = await ReadyEquipment();
        var mine = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;
        var me = _app.User.UserId;
        _app.User.UserId = Guid.NewGuid();
        Assert.NotNull((await _app.Send(new CreateEquipmentBookingCommand(equipment, At(13, 8), At(13, 10)))).Value.Booking);
        Assert.DoesNotContain((await _app.Send(new ListMyEquipmentBookingsQuery())).Value, b => b.Booking.Id == mine.Id);
        _app.User.UserId = me;
        var list = (await _app.Send(new ListMyEquipmentBookingsQuery())).Value;
        var item = Assert.Single(list);
        Assert.Equal(mine.Id, item.Booking.Id);
        Assert.False(string.IsNullOrEmpty(item.EquipmentName));
    }

    [Fact]
    public async Task FR_EQC_001_equipment_without_requirement_configuration_is_undetermined_and_blocked()
    {
        var equipment = await NewEquipment(await NewType());

        var decision = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value;

        Assert.Null(decision.Booking);
        Assert.Equal("Undetermined", decision.Eligibility.Result);
        Assert.Empty(await _app.Asset(db => db.EquipmentBookings.ToListAsync()));
        Assert.Single(await Logs(equipment)); // vẫn lưu căn cứ đánh giá
    }

    [Fact]
    public async Task UAT_X_004_expired_inspection_blocks_even_with_valid_calibration()
    {
        var type = await NewType();
        await Require(type, EquipmentRequirementKind.Calibration);
        await Require(type, EquipmentRequirementKind.Inspection);
        var equipment = await NewEquipment(type);
        await ActiveCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        await ActiveCertificate(equipment, new DateOnly(2025, 11, 1), new DateOnly(2026, 11, 9), EquipmentCertificateKind.Inspection);

        var decision = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value;

        Assert.Null(decision.Booking);
        Assert.Equal("Not_Eligible", decision.Eligibility.Result);
        Assert.All(decision.Eligibility.Reasons, r => Assert.Equal("Inspection", r.Kind));
    }

    [Fact]
    public async Task UAT_X_005_certificate_not_accepted_blocks_booking_and_start()
    {
        var type = await NewType();
        await Require(type);
        var equipment = await NewEquipment(type);
        var certificate = await DraftCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        await Verify(certificate.Id, EquipmentCertificateVerificationStatus.Verified, EquipmentCertificateAcceptanceResult.Not_Accepted);

        Assert.Equal("EQC_CERTIFICATE_NOT_ACCEPTED", (await _app.Send(new SubmitEquipmentCertificateCommand(certificate.Id))).Error.Code);
        var decision = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value;
        Assert.Null(decision.Booking);
        Assert.Equal("Not_Eligible", decision.Eligibility.Result);
    }

    [Fact]
    public async Task UAT_X_006_revocation_after_booking_blocks_start_and_keeps_booking_history()
    {
        var type = await NewType();
        await Require(type);
        var equipment = await NewEquipment(type);
        var certificate = await ActiveCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var booking = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;

        var revoked = await _app.Send(new RevokeEquipmentCertificateCommand(certificate, V((await Certificate(certificate)).RowVersion), "Kết quả đo sai"));
        Assert.Equal("Revoked", revoked.Value.LifecycleStatus);

        _app.Clock.Now = At(12, 8);
        var start = (await _app.Send(new StartEquipmentBookingCommand(booking.Id, V(booking.RowVersion)))).Value;

        Assert.Null(start.Booking);
        Assert.Contains(start.Eligibility.Reasons, r => r.Code == EligibilityEvaluator.CertificateRevoked);
        Assert.Equal(EquipmentBookingStatus.Booked, (await _app.Asset(db => db.EquipmentBookings.SingleAsync())).Status);
        Assert.Equal(2, (await Logs(equipment)).Count(l => l.EquipmentBookingId == booking.Id));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Revoke" && a.BeforeAfter!.Contains("Kết quả đo sai"))));
    }

    [Fact]
    public async Task UAT_X_008_breakdown_after_booking_blocks_start_while_certificate_is_valid()
    {
        var equipment = await ReadyEquipment();
        var booking = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;
        await _app.Send(new CreateMaintenanceRequestCommand(equipment, MaintenanceRequestType.Breakdown, null));

        _app.Clock.Now = At(12, 9);
        var start = (await _app.Send(new StartEquipmentBookingCommand(booking.Id, V(booking.RowVersion)))).Value;

        Assert.Null(start.Booking);
        Assert.Equal(EligibilityEvaluator.EquipmentNotOperational, Assert.Single(start.Eligibility.Reasons).Code);
        var log = (await Logs(equipment)).Last();
        Assert.Equal(At(12, 9), log.UseFrom); // kiểm tra lại từ thời điểm bắt đầu thực tế
    }

    [Fact]
    public async Task API_AST_08_eligible_start_moves_booking_in_use()
    {
        var equipment = await ReadyEquipment();
        var booking = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;
        _app.Clock.Now = At(12, 8);

        var start = (await _app.Send(new StartEquipmentBookingCommand(booking.Id, V(booking.RowVersion)))).Value;

        Assert.Equal("In_Use", start.Booking!.Status);
    }

    [Fact]
    public async Task Overlapping_booking_is_rejected_and_other_users_need_manage_permission()
    {
        var equipment = await ReadyEquipment();
        var booking = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;
        Assert.Equal("AST_BOOKING_OVERLAP", (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 9), At(12, 11)))).Error.Code);

        _app.User.UserId = Guid.NewGuid();
        _app.Permissions.Denied.Add(AssetPermissions.EquipmentBooking.Manage);
        Assert.Equal("AST_BOOKING_NOT_OWNER", (await _app.Send(new CancelEquipmentBookingCommand(booking.Id, V(booking.RowVersion)))).Error.Code);
    }

    // ---- EQC ----

    [Fact]
    public async Task UAT_X_007_certificate_with_empty_end_date_cannot_be_submitted()
    {
        var equipment = await NewEquipment(await NewType());
        var certificate = await DraftCertificate(equipment, new DateOnly(2026, 1, 1), to: null);
        Assert.True((await Verify(certificate.Id)).IsSuccess);

        var submit = await _app.Send(new SubmitEquipmentCertificateCommand(certificate.Id));

        Assert.Equal("EQC_CERTIFICATE_MISSING_EXPIRY", submit.Error.Code);
    }

    [Fact]
    public async Task FR_EQC_004_D16_date_only_validity_is_normalized_to_end_of_local_day()
    {
        var equipment = await NewEquipment(await NewType());
        var certificate = await DraftCertificate(equipment, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 3), withEvidence: false);

        Assert.Equal(new DateTimeOffset(2026, 11, 1, 0, 0, 0, Vn), certificate.ValidFromAt);
        Assert.Equal(new DateTimeOffset(2026, 11, 4, 0, 0, 0, Vn), certificate.ValidUntilAt);

        var reversed = await _app.Send(new CreateEquipmentCertificateCommand(equipment, null, Content(new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 1))));
        Assert.Equal("EQC_CERTIFICATE_VALIDITY_INVALID", reversed.Error.Code);
    }

    [Fact]
    public async Task FR_EQC_006_verification_needs_scope_and_file_and_draft_edits_reset_it()
    {
        var equipment = await NewEquipment(await NewType());
        var bare = await DraftCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), withEvidence: false);
        Assert.Equal("EQC_CERTIFICATE_INCOMPLETE", (await Verify(bare.Id)).Error.Code);

        var full = await DraftCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var verified = (await Verify(full.Id)).Value;
        Assert.Equal(("Verified", "Accepted"), (verified.VerificationStatus, verified.AcceptanceResult));
        Assert.Equal(_app.User.UserId, verified.ReviewerUserId);

        await _app.Send(new AddCertificateScopeCommand(full.Id, "Áp lực", "0–60", "cmH2O", "Đạt"));
        var reset = await Certificate(full.Id);
        Assert.Equal(("Pending", "Pending"), (reset.VerificationStatus, reset.AcceptanceResult));
    }

    [Fact]
    public async Task FR_EQC_007_previous_period_must_be_same_equipment_and_kind_and_old_record_is_kept()
    {
        var type = await NewType();
        var first = await NewEquipment(type, "TB01");
        var second = await NewEquipment(type, "TB02");
        var old = await ActiveCertificate(first, new DateOnly(2025, 11, 1), new DateOnly(2026, 11, 30));

        Assert.Equal("EQC_PREVIOUS_CERTIFICATE_MISMATCH",
            (await _app.Send(new CreateEquipmentCertificateCommand(second, old, Content(new DateOnly(2026, 12, 1), new DateOnly(2027, 11, 30))))).Error.Code);
        Assert.Equal("EQC_PREVIOUS_CERTIFICATE_MISMATCH",
            (await _app.Send(new CreateEquipmentCertificateCommand(first, old, Content(new DateOnly(2026, 12, 1), new DateOnly(2027, 11, 30),
                EquipmentCertificateKind.Inspection)))).Error.Code);

        var renewal = await _app.Send(new CreateEquipmentCertificateCommand(first, old, Content(new DateOnly(2026, 12, 1), new DateOnly(2027, 11, 30), number: "HC-02")));
        Assert.Equal(old, renewal.Value.PreviousCertificateId);
        Assert.Equal("Active", (await Certificate(old)).LifecycleStatus); // không thay giấy cũ sớm
        var edit = await _app.Send(new UpdateEquipmentCertificateCommand(old, V((await Certificate(old)).RowVersion), null,
            Content(new DateOnly(2025, 11, 1), new DateOnly(2027, 1, 1))));
        Assert.Equal("EQC_CERTIFICATE_NOT_DRAFT", edit.Error.Code); // bản đã duyệt giữ nguyên
    }

    [Fact]
    public async Task BR_EQC_01_exemption_needs_special_permission_and_new_version_closes_previous()
    {
        var type = await NewType();
        _app.Permissions.Denied.Add(CertificatePermissions.RequirementExempt);
        Assert.Equal(ErrorType.Forbidden, (await Require(type, required: false)).Error.Type);
        Assert.Contains(_app.Denied.Records, r => r.Permission == CertificatePermissions.RequirementExempt);

        var v1 = (await Require(type, from: new DateOnly(2026, 1, 1))).Value;
        Assert.Equal("EQC_REQUIREMENT_VERSION_ORDER", (await Require(type, from: new DateOnly(2025, 6, 1))).Error.Code);
        var v2 = (await Require(type, from: new DateOnly(2026, 7, 1))).Value;

        Assert.Equal(2, v2.VersionNumber);
        var versions = (await _app.Send(new ListEquipmentRequirementsQuery(type, null, null, null))).Value;
        Assert.Equal(new DateOnly(2026, 7, 1), versions.Single(r => r.Id == v1.Id).EffectiveTo);
        Assert.Equal(v2.Id, Assert.Single((await _app.Send(new ListEquipmentRequirementsQuery(type, null, null, new DateOnly(2026, 11, 10)))).Value).Id);
    }

    [Fact]
    public async Task FR_EQC_006_internal_approval_runs_through_SYS_workflow()
    {
        var approver = await NewUser("eqa");
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT-GIAY", "Phê duyệt giấy thiết bị", "Equipment_Certificate"))).Value;
        var json = $$"""{ "steps": [ { "code": "DUYET", "order": 1, "approver": { "type": "Users", "userIds": ["{{approver}}"] } } ] }""";
        var version = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id, json, _app.Clock.Now.AddDays(-1)))).Value;
        await _app.Send(new ActivateWorkflowVersionCommand(version.Id, V(version.RowVersion)));

        var equipment = await NewEquipment(await NewType());
        var certificate = await DraftCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        await Verify(certificate.Id);
        var instance = (await _app.Send(new SubmitEquipmentCertificateCommand(certificate.Id))).Value;
        Assert.Equal("In_Review", instance.Status);

        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync(t => t.WorkflowInstanceId == instance.Id));
        _app.User.UserId = approver;
        Assert.True((await _app.Send(new DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null))).IsSuccess);
        await _app.RunWorkflowOutboxAsync();

        Assert.Equal("Active", (await Certificate(certificate.Id)).LifecycleStatus);
    }

    [Fact]
    public async Task FR_AST_006_disposal_waits_for_return_and_disposed_equipment_gets_no_new_use()
    {
        var equipment = await ReadyEquipment();
        var unit = await NewDepartment("KN");
        var assignment = (await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(1, 8), null))).Value;

        Assert.Equal("AST_EQUIPMENT_DISPOSAL_ASSIGNED", (await _app.Send(new SubmitEquipmentDisposalCommand(equipment))).Error.Code);

        await _app.Send(new CancelEquipmentAssignmentCommand(assignment.Id, V(assignment.RowVersion)));
        await _app.ApproveAsync("Equipment_Disposal", equipment);
        Assert.Equal("Disposed", (await Equipment(equipment)).LifecycleStatus);

        var evaluation = (await _app.Send(new EvaluateEligibilityCommand(equipment, At(12, 8), At(12, 10)))).Value;
        Assert.Contains(evaluation.Reasons, r => r.Code == EligibilityEvaluator.EquipmentNotActive);
        Assert.Equal("AST_EQUIPMENT_DISPOSED", (await _app.Send(new CreateMaintenanceRequestCommand(equipment, MaintenanceRequestType.Breakdown, null))).Error.Code);
        Assert.Single((await _app.Send(new ListEquipmentAssignmentsQuery(equipment, null))).Value); // hồ sơ cũ vẫn tra cứu
    }

    // ---- Báo cáo, xuất ----

    [Fact]
    public async Task API_AST_06_report_by_unit_and_status_due_maintenance_and_cost()
    {
        var type = await NewType();
        var unit = await NewDepartment("KN");
        var held = await NewEquipment(type, "TB01");
        var assignment = (await _app.Send(new CreateEquipmentAssignmentCommand(held, null, unit, At(1, 8), null))).Value;
        await _app.Asset(async db =>
        {
            (await db.EquipmentAssignments.SingleAsync(a => a.Id == assignment.Id)).Accept();
            return await db.SaveChangesAsync();
        });
        var broken = await NewEquipment(type, "TB02");
        var repair = (await _app.Send(new CreateMaintenanceRequestCommand(broken, MaintenanceRequestType.Breakdown, null))).Value;
        var started = (await _app.Send(new StartMaintenanceRequestCommand(repair.Id, V(repair.RowVersion)))).Value;
        await _app.Send(new CompleteMaintenanceRequestCommand(started.Id, V(started.RowVersion), "Thay nguồn", 3_000_000m, true));
        await _app.Send(new CreateMaintenanceRequestCommand(held, MaintenanceRequestType.Preventive, new DateOnly(2026, 11, 5)));

        var report = (await _app.Send(new GetEquipmentReportQuery(null, null, null, null, false))).Value;

        Assert.Equal(2, report.TotalEquipment);
        Assert.Contains(report.Statuses, s => s.DepartmentCode == "KN" && s.Count == 1);
        Assert.Contains(report.Statuses, s => s.DepartmentId == null && s.Count == 1);
        Assert.True(Assert.Single(report.MaintenanceDue).Overdue);
        Assert.Equal(3_000_000m, Assert.Single(report.Costs).BreakdownCost);
        var csv = Encoding.UTF8.GetString(AssetReportCsv.Write(report, "Costs"));
        Assert.Contains("TB02", csv);
    }

    [Fact]
    public async Task API_EQC_06_report_lists_expiring_certificates_gaps_and_unconfigured_equipment()
    {
        var type = await NewType();
        await Require(type);
        var covered = await NewEquipment(type, "TB01");
        var old = await ActiveCertificate(covered, new DateOnly(2025, 11, 1), new DateOnly(2026, 11, 20));
        await ActiveCertificate(covered, new DateOnly(2026, 11, 21), new DateOnly(2027, 11, 20));
        var gap = await NewEquipment(type, "TB02");
        await ActiveCertificate(gap, new DateOnly(2025, 11, 1), new DateOnly(2026, 11, 25));
        var unconfigured = await NewEquipment(await NewType("KHAC"), "TB03");

        var report = (await _app.Send(new GetCertificateReportQuery(null, null, null, false))).Value;

        Assert.Equal(2, report.Expiring.Count);
        Assert.False(report.Expiring.Single(r => r.CertificateId == old).GapAfterExpiry);
        Assert.True(report.Expiring.Single(r => r.EquipmentCode == "TB02").GapAfterExpiry);
        Assert.Equal(unconfigured, Assert.Single(report.Unconfigured).EquipmentId);
    }

    [Fact]
    public async Task FR_SYS_006_equipment_export_follows_scope_and_is_audited()
    {
        var type = await NewType();
        var mine = await NewEquipment(type, "TB01");
        await NewEquipment(type, "TB02");
        _app.Permissions.Scopes[AssetPermissions.Equipment.Read] = [new PermissionScope(ScopeTypes.AssignedRecord, mine)];

        var file = (await _app.Send(new ExportDataQuery("Equipment", new Dictionary<string, string?>()))).Value;
        var lines = Encoding.UTF8.GetString(file.Content).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Equipment_Code,Equipment_Name,Equipment_Type_Code", lines[0]);
        Assert.StartsWith("TB01,", lines[1]);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceType == "Export:Equipment")));
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetEquipmentQuery(Guid.Empty))).Error.Type);
    }

    // ---- Rà soát luồng nghiệp vụ 2026-12-11: B7, B8, B13, C10, C11 ----

    private Task<Guid> EqmUser() => _app.Sec(async db =>
    {
        var role = Ems.Modules.Security.Domain.Roles.Role.Create(_app.User.CompanyId, "EQM", "Quản lý thiết bị");
        var user = User.Create(_app.User.CompanyId, "eqm", UserType.Service, null, null);
        db.Roles.Add(role);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.UserRoles.Add(UserRole.Create(_app.User.CompanyId, user.Id, role.Id, RoleScopeType.Company, null, _app.Clock.Now.AddDays(-1), null));
        await db.SaveChangesAsync();
        return user.Id;
    });

    private Task<bool> Notified(Guid user, Guid sourceId) =>
        _app.Eml(db => db.Notifications.AnyAsync(n => n.UserId == user && n.SourceId == sourceId));

    [Fact]
    public async Task B7_manual_technical_status_allows_operational_faulty_only()
    {
        var equipment = await NewEquipment(await NewType());
        var faulty = (await _app.Send(new ChangeTechnicalStatusCommand(equipment, V((await Equipment(equipment)).RowVersion),
            EquipmentTechnicalStatus.Faulty))).Value;
        Assert.Equal("Faulty", faulty.TechnicalStatus);
        // Đang bảo trì chỉ vào/ra qua yêu cầu bảo trì (FR-AST-004/005, CL07), không đổi tay.
        Assert.Equal("AST_EQUIPMENT_TECHNICAL_INVALID_STATUS_TRANSITION", (await _app.Send(new ChangeTechnicalStatusCommand(equipment,
            V(faulty.RowVersion), EquipmentTechnicalStatus.Under_Maintenance))).Error.Code);
        var back = (await _app.Send(new ChangeTechnicalStatusCommand(equipment, V((await Equipment(equipment)).RowVersion),
            EquipmentTechnicalStatus.Operational))).Value;
        Assert.Equal("Operational", back.TechnicalStatus);

        // Luồng bảo trì: Operational → Under_Maintenance → Operational qua máy trạng thái đầy đủ.
        var plan = (await _app.Send(new CreateMaintenanceRequestCommand(equipment, MaintenanceRequestType.Preventive, new DateOnly(2026, 11, 20)))).Value;
        await _app.Send(new StartMaintenanceRequestCommand(plan.Id, V(plan.RowVersion)));
        Assert.Equal("Under_Maintenance", (await Equipment(equipment)).TechnicalStatus);
        // Đang có yêu cầu bảo trì mở: không đổi tay (chỉ đóng yêu cầu mới trả trạng thái).
        Assert.Equal("AST_EQUIPMENT_HAS_OPEN_MAINTENANCE", (await _app.Send(new ChangeTechnicalStatusCommand(equipment,
            V((await Equipment(equipment)).RowVersion), EquipmentTechnicalStatus.Operational))).Error.Code);
    }

    [Fact]
    public async Task B8_rejected_draft_certificate_can_be_cancelled_and_is_ignored_by_eligibility()
    {
        var type = await NewType();
        await Require(type);
        var equipment = await NewEquipment(type);
        var pending = await DraftCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        Assert.Equal("EQC_CERTIFICATE_NOT_REJECTED",
            (await _app.Send(new CancelEquipmentCertificateCommand(pending.Id, V(pending.RowVersion)))).Error.Code);

        await Verify(pending.Id, EquipmentCertificateVerificationStatus.Verified, EquipmentCertificateAcceptanceResult.Not_Accepted);
        var cancelled = (await _app.Send(new CancelEquipmentCertificateCommand(pending.Id, V((await Certificate(pending.Id)).RowVersion), "Sai số máy")))
            .Value;
        Assert.Equal("Cancelled", cancelled.LifecycleStatus);
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.ResourceId == pending.Id && a.Action == "Cancel")));
        Assert.Equal("EQC_CERTIFICATE_NOT_DRAFT",
            (await _app.Send(new CancelEquipmentCertificateCommand(pending.Id, V(cancelled.RowVersion)))).Error.Code);
        Assert.Equal(1, await _app.Asset(db => db.EquipmentCertificates.CountAsync())); // không xóa
    }

    [Fact]
    public async Task C11_rejected_certificate_opens_recertification_request_and_notifies_equipment_managers_once()
    {
        var eqm = await EqmUser();
        var equipment = await NewEquipment(await NewType());
        var certificate = await DraftCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        await Verify(certificate.Id, EquipmentCertificateVerificationStatus.Rejected, EquipmentCertificateAcceptanceResult.Not_Accepted);

        var request = Assert.Single(await _app.Asset(db => db.MaintenanceRequests.Where(r => r.EquipmentId == equipment).ToListAsync()));
        Assert.Equal((MaintenanceRequestType.Recertification, MaintenanceRequestStatus.Open), (request.Type, request.Status));
        Assert.Equal(1, await _app.RunOutboxAsync("RecertificationRequested"));
        Assert.True(await Notified(eqm, request.Id));

        // Giấy thứ hai cũng bị từ chối khi hồ sơ cũ còn mở: không mở hồ sơ trùng.
        var second = await DraftCertificate(equipment, new DateOnly(2026, 2, 1), new DateOnly(2026, 12, 31));
        await Verify(second.Id, EquipmentCertificateVerificationStatus.Verified, EquipmentCertificateAcceptanceResult.Not_Accepted);
        Assert.Equal(1, await _app.Asset(db => db.MaintenanceRequests.CountAsync(r => r.EquipmentId == equipment)));
    }

    [Fact]
    public async Task C11_accepted_certificate_opens_no_handling_request()
    {
        var equipment = await NewEquipment(await NewType());
        await ActiveCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        Assert.False(await _app.Asset(db => db.MaintenanceRequests.AnyAsync()));
    }

    [Fact]
    public async Task C10_handover_of_equipment_requiring_inspection_is_blocked_unless_eligible()
    {
        var type = await NewType();
        await Require(type);
        var equipment = await NewEquipment(type);
        var unit = await NewDepartment("KN");

        Assert.Equal("EQC_ASSIGNMENT_NOT_ELIGIBLE",
            (await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(10, 8), null))).Error.Code);
        Assert.Empty(await _app.Asset(db => db.EquipmentAssignments.ToListAsync()));
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, Assert.Single(await Logs(equipment)).Result); // căn cứ chặn được lưu

        await ActiveCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        Assert.True((await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(10, 8), null))).IsSuccess);
    }

    [Fact]
    public async Task C10_handover_acceptance_rechecks_eligibility_after_certificate_revoked()
    {
        var type = await NewType();
        await Require(type);
        var equipment = await NewEquipment(type);
        var certificate = await ActiveCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var manager = await NewEmployee("QL01");
        var unit = await NewDepartment("KN", manager);
        var assignment = (await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, unit, At(10, 8), null))).Value;
        await _app.Send(new RevokeEquipmentCertificateCommand(certificate, V((await Certificate(certificate)).RowVersion), "Sai phạm vi đo"));

        _app.User.UserId = await NewUser("manager", manager);
        Assert.Equal("EQC_ASSIGNMENT_NOT_ELIGIBLE",
            (await _app.Send(new AcceptEquipmentAssignmentCommand(assignment.Id, V(assignment.RowVersion)))).Error.Code);
        Assert.Equal("Pending_Acceptance", (await _app.Asset(db => db.EquipmentAssignments.SingleAsync())).Status.ToString());
    }

    [Fact]
    public async Task C10_handover_of_equipment_without_inspection_requirement_is_not_checked()
    {
        var equipment = await NewEquipment(await NewType());
        Assert.True((await _app.Send(new CreateEquipmentAssignmentCommand(equipment, null, await NewDepartment("KN"), At(10, 8), null))).IsSuccess);
        Assert.Empty(await Logs(equipment));
    }

    [Fact]
    public async Task C10_revoking_certificate_notifies_holders_of_future_bookings()
    {
        var type = await NewType();
        await Require(type);
        var equipment = await NewEquipment(type);
        var certificate = await ActiveCertificate(equipment, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var booking = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;

        await _app.Send(new RevokeEquipmentCertificateCommand(certificate, V((await Certificate(certificate)).RowVersion), "Sai phạm vi đo"));
        Assert.Equal(1, await _app.RunOutboxAsync("EquipmentBookingsAffected"));
        Assert.True(await Notified(_app.User.UserId, booking.Id));
    }

    [Fact]
    public async Task C10_breakdown_report_notifies_holders_of_future_bookings_and_none_when_no_booking()
    {
        var equipment = await ReadyEquipment();
        var other = await ReadyEquipment("TB02", (await Equipment(equipment)).TypeId);
        var booking = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;

        await _app.Send(new CreateMaintenanceRequestCommand(equipment, MaintenanceRequestType.Breakdown, null));
        await _app.Send(new CreateMaintenanceRequestCommand(other, MaintenanceRequestType.Breakdown, null));
        Assert.Equal(1, await _app.RunOutboxAsync("EquipmentBookingsAffected"));
        Assert.True(await Notified(_app.User.UserId, booking.Id));
        Assert.Equal(1, await _app.Eml(db => db.Notifications.CountAsync(n => n.SourceType == "Equipment_Booking")));
    }

    [Fact]
    public async Task B13_booking_that_already_ended_is_rejected_BookingInPast()
    {
        var equipment = await ReadyEquipment();
        Assert.Equal("AST_BOOKING_IN_PAST", (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(9, 8), At(9, 10)))).Error.Code);
        Assert.Empty(await _app.Asset(db => db.EquipmentBookings.ToListAsync()));
    }

    [Fact]
    public async Task B13_starting_after_booking_window_ended_is_rejected_BookingWindowOver()
    {
        var equipment = await ReadyEquipment();
        var booking = (await _app.Send(new CreateEquipmentBookingCommand(equipment, At(12, 8), At(12, 10)))).Value.Booking!;
        _app.Clock.Now = At(12, 10); // [đầu, cuối): đúng giờ kết thúc là hết khung
        Assert.Equal("AST_BOOKING_WINDOW_OVER", (await _app.Send(new StartEquipmentBookingCommand(booking.Id, V(booking.RowVersion)))).Error.Code);
        Assert.Equal(EquipmentBookingStatus.Booked, (await _app.Asset(db => db.EquipmentBookings.SingleAsync())).Status);
    }

    public void Dispose() => _app.Dispose();
}
