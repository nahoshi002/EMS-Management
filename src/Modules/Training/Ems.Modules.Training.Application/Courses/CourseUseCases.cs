using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Training.Contracts;
using Ems.Modules.Training.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Training.Application.Courses;

// FR-TRN-001..006 (UAT-087..092), BR-CER-01, SQ09, AC06, API-TRN-01..07 – chốt 2026-11-12.

// ---- Nhu cầu (FR-TRN-001) ----

[RequirePermission(TrainingPermissions.NeedRead)]
public sealed record ListTrainingNeedsQuery(TrainingNeedStatus? Status) : IQuery<IReadOnlyList<TrainingNeedDto>>;

[RequirePermission(TrainingPermissions.NeedCreate)]
public sealed record CreateTrainingNeedCommand(Guid? EmployeeId, Guid? PositionId, Guid? CredentialTypeId, string Objective, string Reason)
    : ICommand<TrainingNeedDto>;

[RequirePermission(TrainingPermissions.NeedManage)]
public sealed record PlanTrainingNeedCommand(Guid Id, byte[] RowVersion, Guid TrainingCourseId) : ICommand<TrainingNeedDto>;

[RequirePermission(TrainingPermissions.NeedManage)]
public sealed record CloseTrainingNeedCommand(Guid Id, byte[] RowVersion, bool Rejected, string Reason) : ICommand<TrainingNeedDto>;

// ---- Khóa học (FR-TRN-002/003/006, API-TRN-01..05) ----

[RequirePermission(TrainingPermissions.CourseRead)]
/// <param name="StartingWithinDays">Đã duyệt và bắt đầu trong N ngày tới – thẻ trang chủ TRN.Courses_Upcoming.</param>
public sealed record ListTrainingCoursesQuery(TrainingCourseStatus? Status, int? StartingWithinDays = null) : IQuery<IReadOnlyList<TrainingCourseDto>>;

[RequirePermission(TrainingPermissions.CourseRead)]
public sealed record GetTrainingCourseQuery(Guid Id) : IQuery<TrainingCourseViewDto>;

[RequirePermission(TrainingPermissions.CourseManage)]
public sealed record CreateTrainingCourseCommand(string Code, string Name, DateTimeOffset StartAt, DateTimeOffset EndAt, decimal? BudgetAmount, string? CurrencyCode,
    string? Instructor, string? Location, Guid? CredentialTypeId) : ICommand<TrainingCourseViewDto>;

/// <summary>API-TRN-04 (If-Match). Khóa học đã duyệt mà tăng dự toán quá ngưỡng → về Draft, phải trình lại (FR-TRN-002).</summary>
[RequirePermission(TrainingPermissions.CourseManage)]
public sealed record UpdateTrainingCourseCommand(Guid Id, byte[] RowVersion, string Name, DateTimeOffset StartAt, DateTimeOffset EndAt, decimal? BudgetAmount,
    string? CurrencyCode, string? Instructor, string? Location, Guid? CredentialTypeId) : ICommand<TrainingCourseViewDto>;

/// <summary>API-TRN-05: trình khóa học kèm danh sách học viên chờ duyệt (202).</summary>
[RequirePermission(TrainingPermissions.CourseSubmit)]
public sealed record SubmitTrainingCourseCommand(Guid Id, byte[] RowVersion) : ICommand<WorkflowInstanceDto>; // If-Match (quy tắc 9, B6)

[RequirePermission(TrainingPermissions.CourseManage)]
public sealed record StartTrainingCourseCommand(Guid Id, byte[] RowVersion) : ICommand<TrainingCourseViewDto>;

/// <summary>FR-TRN-006: kết thúc kèm chi phí thực tế (cùng tiền tệ dự toán).</summary>
[RequirePermission(TrainingPermissions.CourseManage)]
public sealed record CompleteTrainingCourseCommand(Guid Id, byte[] RowVersion, decimal? ActualCost) : ICommand<TrainingCourseViewDto>;

[RequirePermission(TrainingPermissions.CourseManage)]
public sealed record CancelTrainingCourseCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<TrainingCourseViewDto>;

// ---- Ghi danh, kết quả (FR-TRN-003/004/005, API-TRN-07) ----

/// <summary>API-TRN-07: ghi danh – chặn trùng cùng lớp; trùng giờ lớp khác chỉ cảnh báo.</summary>
[RequirePermission(TrainingPermissions.EnrollmentManage)]
public sealed record EnrollCommand(Guid TrainingCourseId, Guid EmployeeId) : ICommand<TrainingEnrollmentViewDto>;

/// <summary>Học viên thêm sau khi khóa học đã duyệt: trình SYS riêng (202).</summary>
[RequirePermission(TrainingPermissions.CourseSubmit)]
public sealed record SubmitEnrollmentCommand(Guid Id, byte[] RowVersion) : ICommand<WorkflowInstanceDto>; // If-Match (B6)

[RequirePermission(TrainingPermissions.EnrollmentManage)]
public sealed record WithdrawEnrollmentCommand(Guid Id, byte[] RowVersion, string Reason) : ICommand<TrainingEnrollmentViewDto>; // If-Match (B6)

[RequirePermission(TrainingPermissions.EnrollmentManage)]
public sealed record RecordEnrollmentResultCommand(Guid Id, byte[] RowVersion, string? Attendance, string? Completion, string? Assessment, string? AssessmentNote)
    : ICommand<TrainingEnrollmentViewDto>;

/// <summary>FR-TRN-005, SQ09: lập hồ sơ chứng chỉ chờ xác minh (CER) cho học viên đạt.</summary>
[RequirePermission(TrainingPermissions.EnrollmentManage)]
public sealed record RecordEnrollmentCredentialCommand(Guid Id, byte[] RowVersion, string Number, string Issuer, DateOnly ValidFrom, DateOnly? ValidTo,
    bool NoExpiry, Guid? DocumentId) : ICommand<TrainingEnrollmentViewDto>;

/// <summary>API-TRN-06: khóa học bắt đầu trong kỳ [From, To] (giờ Việt Nam, tính cả ngày To).</summary>
[RequirePermission(TrainingPermissions.ReportRead)]
public sealed record GetTrainingReportQuery(DateOnly From, DateOnly To) : IQuery<TrainingReportDto>;

internal sealed class CreateNeedValidator : AbstractValidator<CreateTrainingNeedCommand>
{
    public CreateNeedValidator()
    {
        RuleFor(x => x.Objective).RequiredText(1000);
        RuleFor(x => x.Reason).RequiredText(1000);
    }
}

internal sealed class CloseNeedValidator : AbstractValidator<CloseTrainingNeedCommand>
{
    public CloseNeedValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class CreateCourseValidator : AbstractValidator<CreateTrainingCourseCommand>
{
    public CreateCourseValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class UpdateCourseValidator : AbstractValidator<UpdateTrainingCourseCommand>
{
    public UpdateCourseValidator() => RuleFor(x => x.Name).RequiredText(200);
}

internal sealed class CancelCourseValidator : AbstractValidator<CancelTrainingCourseCommand>
{
    public CancelCourseValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class WithdrawValidator : AbstractValidator<WithdrawEnrollmentCommand>
{
    public WithdrawValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class RecordCredentialValidator : AbstractValidator<RecordEnrollmentCredentialCommand>
{
    public RecordCredentialValidator()
    {
        RuleFor(x => x.Number).RequiredText(150);
        RuleFor(x => x.Issuer).RequiredText(300);
    }
}

/// <summary>Bản xem khóa học/ghi danh dùng chung.</summary>
internal sealed class CourseViews(ITrainingDbContext db)
{
    public async Task<TrainingEnrollmentViewDto> EnrollmentAsync(TrainingEnrollment enrollment, IReadOnlyList<string> warnings, CancellationToken cancellationToken)
    {
        var state = await db.TrainingEnrollmentStates.AsNoTracking().FirstAsync(s => s.TrainingEnrollmentId == enrollment.Id, cancellationToken);
        return new TrainingEnrollmentViewDto(enrollment.ToDto(), state.Status.ToString(), state.Reason, warnings);
    }

    /// <param name="employees">C16: chỉ học viên/đề nghị của nhân viên trong phạm vi (null = toàn công ty).</param>
    public async Task<TrainingCourseViewDto> CourseAsync(TrainingCourse course, CancellationToken cancellationToken,
        IReadOnlyCollection<Guid>? employees = null, Guid? me = null)
    {
        var detail = await db.TrainingCourseDetails.AsNoTracking().FirstAsync(d => d.TrainingCourseId == course.Id, cancellationToken);
        var scope = employees?.ToList();
        var enrollments = await (from e in db.TrainingEnrollments.AsNoTracking()
                                 join s in db.TrainingEnrollmentStates.AsNoTracking() on e.Id equals s.TrainingEnrollmentId
                                 where e.TrainingCourseId == course.Id && (scope == null || scope.Contains(e.EmployeeId))
                                 orderby e.CreatedAt
                                 select new { e, s.Status, s.Reason }).ToListAsync(cancellationToken);
        var needs = await db.TrainingNeeds.AsNoTracking().Where(n => n.TrainingCourseId == course.Id)
            .Where(n => scope == null || (n.EmployeeId != null && scope.Contains(n.EmployeeId.Value)) || n.CreatedByUserId == me)
            .Select(TrainingNeedMappings.Projection).ToListAsync(cancellationToken);
        return new TrainingCourseViewDto(course.ToDto(), detail.ToDto(),
            enrollments.Select(x => new TrainingEnrollmentViewDto(x.e.ToDto(), x.Status.ToString(), x.Reason, [])).ToList(), needs);
    }

    public static string VersionOf(TrainingCourse c, TrainingCourseDetail d, IEnumerable<Guid> pending) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", c.Id, c.Code, c.Name, c.StartAt.UtcTicks, c.EndAt.UtcTicks, c.BudgetAmount,
            d.Instructor, d.Location, d.CurrencyCode, d.CredentialTypeId, string.Join(",", pending.Order())))));
}

internal sealed class TrainingHandlers(
    ITrainingDbContext db,
    CourseViews views,
    IOptions<TrainingOptions> options,
    IHumanResourceModuleApi humanResource,
    ICredentialModuleApi credentials,
    IOrganizationModuleApi organization,
    IWorkflowModuleApi workflow,
    ICurrentUser currentUser,
    TrainingAccess access,
    IModuleTransaction transaction,
    TimeProvider clock) :
    IQueryHandler<ListTrainingNeedsQuery, IReadOnlyList<TrainingNeedDto>>,
    ICommandHandler<CreateTrainingNeedCommand, TrainingNeedDto>,
    ICommandHandler<PlanTrainingNeedCommand, TrainingNeedDto>,
    ICommandHandler<CloseTrainingNeedCommand, TrainingNeedDto>,
    IQueryHandler<ListTrainingCoursesQuery, IReadOnlyList<TrainingCourseDto>>,
    IQueryHandler<GetTrainingCourseQuery, TrainingCourseViewDto>,
    ICommandHandler<CreateTrainingCourseCommand, TrainingCourseViewDto>,
    ICommandHandler<UpdateTrainingCourseCommand, TrainingCourseViewDto>,
    ICommandHandler<SubmitTrainingCourseCommand, WorkflowInstanceDto>,
    ICommandHandler<StartTrainingCourseCommand, TrainingCourseViewDto>,
    ICommandHandler<CompleteTrainingCourseCommand, TrainingCourseViewDto>,
    ICommandHandler<CancelTrainingCourseCommand, TrainingCourseViewDto>,
    ICommandHandler<EnrollCommand, TrainingEnrollmentViewDto>,
    ICommandHandler<SubmitEnrollmentCommand, WorkflowInstanceDto>,
    ICommandHandler<WithdrawEnrollmentCommand, TrainingEnrollmentViewDto>,
    ICommandHandler<RecordEnrollmentResultCommand, TrainingEnrollmentViewDto>,
    ICommandHandler<RecordEnrollmentCredentialCommand, TrainingEnrollmentViewDto>,
    IQueryHandler<GetTrainingReportQuery, TrainingReportDto>
{
    // ---- Nhu cầu ----

    public async Task<Result<IReadOnlyList<TrainingNeedDto>>> Handle(ListTrainingNeedsQuery query, CancellationToken cancellationToken)
    {
        // C16: đề nghị của nhân viên trong phạm vi, hoặc do chính mình lập; đề nghị theo chức danh chỉ phạm vi toàn công ty.
        var scope = (await access.EmployeesAsync(TrainingPermissions.NeedRead, cancellationToken))?.ToList();
        var me = access.Me;
        return await db.TrainingNeeds.AsNoTracking().Where(n => query.Status == null || n.Status == query.Status)
            .Where(n => scope == null || (n.EmployeeId != null && scope.Contains(n.EmployeeId.Value)) || n.CreatedByUserId == me)
            .OrderByDescending(n => n.CreatedAt).Select(TrainingNeedMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<TrainingNeedDto>> Handle(CreateTrainingNeedCommand command, CancellationToken cancellationToken)
    {
        if (command.EmployeeId is { } employee && (!await humanResource.EmployeeExistsAsync(employee, cancellationToken)
                                                  || !await access.CanAccessAsync(TrainingPermissions.NeedCreate, employee, cancellationToken)))
            return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        if (command.PositionId is { } position && !await organization.PositionExistsAsync(position, cancellationToken))
            return CommonErrors.ReferenceNotFound("Position", "positionId");
        if (command.CredentialTypeId is { } type && await credentials.GetCredentialTypeAsync(type, cancellationToken) is null)
            return CommonErrors.ReferenceNotFound("Credential_Type", "credentialTypeId");
        var need = TrainingNeed.Create(currentUser.CompanyId, command.EmployeeId, command.PositionId, command.CredentialTypeId, command.Objective, command.Reason);
        db.TrainingNeeds.Add(need);
        await db.SaveChangesAsync(cancellationToken);
        return need.ToDto();
    }

    public async Task<Result<TrainingNeedDto>> Handle(PlanTrainingNeedCommand command, CancellationToken cancellationToken)
    {
        var need = await ManagedNeedAsync(command.Id, cancellationToken);
        if (need is null) return CommonErrors.NotFound(nameof(TrainingNeed));
        var version = db.CheckAndTrackVersion(need, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var course = await db.TrainingCourses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == command.TrainingCourseId, cancellationToken);
        if (course is null) return CommonErrors.ReferenceNotFound(nameof(TrainingCourse), "trainingCourseId");
        if (!course.IsOpen) return TrainingErrors.EnrollmentClosed;
        need.Plan(course.Id);
        await db.SaveChangesAsync(cancellationToken);
        return need.ToDto();
    }

    public async Task<Result<TrainingNeedDto>> Handle(CloseTrainingNeedCommand command, CancellationToken cancellationToken)
    {
        var need = await ManagedNeedAsync(command.Id, cancellationToken);
        if (need is null) return CommonErrors.NotFound(nameof(TrainingNeed));
        var version = db.CheckAndTrackVersion(need, command.RowVersion);
        if (version.IsFailure) return version.Error;
        need.Close(command.Rejected);
        db.RecordAccess("Training_Need", need.Id, command.Rejected ? "Reject" : "Close", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return need.ToDto();
    }

    // ---- Khóa học ----

    public async Task<Result<IReadOnlyList<TrainingCourseDto>>> Handle(ListTrainingCoursesQuery query, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var until = now.AddDays(query.StartingWithinDays ?? 0);
        return await (await access.CoursesAsync(db, TrainingPermissions.CourseRead, cancellationToken)).AsNoTracking() // C16
            .Where(c => query.Status == null || c.Status == query.Status)
            .Where(c => query.StartingWithinDays == null || (c.Status == TrainingCourseStatus.Approved && c.StartAt >= now && c.StartAt <= until))
            .OrderByDescending(c => c.StartAt)
            .Select(TrainingCourseMappings.Projection).ToListAsync(cancellationToken);
    }

    public async Task<Result<TrainingCourseViewDto>> Handle(GetTrainingCourseQuery query, CancellationToken cancellationToken)
    {
        var course = await (await access.CoursesAsync(db, TrainingPermissions.CourseRead, cancellationToken)).AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == query.Id, cancellationToken);
        return course is null ? CommonErrors.NotFound(nameof(TrainingCourse)) : await CourseViewAsync(course, cancellationToken);
    }

    /// <summary>C16: bản xem khóa học chỉ gồm học viên/đề nghị trong phạm vi quyền xem khóa học.</summary>
    private async Task<TrainingCourseViewDto> CourseViewAsync(TrainingCourse course, CancellationToken cancellationToken) =>
        await views.CourseAsync(course, cancellationToken, await access.EmployeesAsync(TrainingPermissions.CourseRead, cancellationToken), access.Me);

    /// <summary>C16: đề nghị xử lý được – của nhân viên trong phạm vi quyền xử lý; đề nghị theo chức danh cần phạm vi toàn công ty.</summary>
    private async Task<TrainingNeed?> ManagedNeedAsync(Guid id, CancellationToken cancellationToken)
    {
        var need = await db.TrainingNeeds.FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (need is null) return null;
        var scope = await access.EmployeesAsync(TrainingPermissions.NeedManage, cancellationToken);
        return scope is null || (need.EmployeeId is { } employee && scope.Contains(employee)) ? need : null;
    }

    public async Task<Result<TrainingCourseViewDto>> Handle(CreateTrainingCourseCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.TrainingCourses.AnyAsync(c => c.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(TrainingCourse), code);
        var type = await CheckCredentialTypeAsync(command.CredentialTypeId, cancellationToken);
        if (type.IsFailure) return type.Error;
        var course = TrainingCourse.Create(currentUser.CompanyId, code, command.Name, command.StartAt, command.EndAt, command.BudgetAmount);
        db.TrainingCourses.Add(course); // EF sinh khóa khi Add – bảng chi tiết cần khóa này
        var detail = TrainingCourseDetail.Create(course.CompanyId, course.Id);
        detail.Set(command.Instructor, command.Location, command.CurrencyCode, command.CredentialTypeId, command.BudgetAmount);
        db.TrainingCourseDetails.Add(detail);
        await db.SaveChangesAsync(cancellationToken);
        return await CourseViewAsync(course, cancellationToken);
    }

    public async Task<Result<TrainingCourseViewDto>> Handle(UpdateTrainingCourseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCourseAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var course = loaded.Value;
        if (!course.IsEditable) return TrainingErrors.CourseLocked;
        var type = await CheckCredentialTypeAsync(command.CredentialTypeId, cancellationToken);
        if (type.IsFailure) return type.Error;
        var approvedBudget = course.BudgetAmount;
        var wasApproved = course.Status == TrainingCourseStatus.Approved;
        course.Set(command.Name, command.StartAt, command.EndAt, command.BudgetAmount);
        var detail = await db.TrainingCourseDetails.FirstAsync(d => d.TrainingCourseId == course.Id, cancellationToken);
        detail.Set(command.Instructor, command.Location, command.CurrencyCode, command.CredentialTypeId, command.BudgetAmount);
        // FR-TRN-002: thay đổi tổng chi vượt ngưỡng phải duyệt lại.
        if (wasApproved && options.Value.RequiresReapproval(approvedBudget, command.BudgetAmount))
        {
            course.ReturnToDraft();
            db.RecordAccess(CourseWorkflow.Type, course.Id, "Budget_Reapproval", new { from = approvedBudget, to = command.BudgetAmount });
        }
        await db.SaveChangesAsync(cancellationToken);
        return await CourseViewAsync(course, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitTrainingCourseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCourseAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var course = loaded.Value;
        if (course.Status != TrainingCourseStatus.Draft) return TrainingErrors.CourseLocked;
        course.Submit();
        // B2 (SQ00): khóa học + quy trình SYS trong cùng một giao dịch (không còn bù trừ sau lưu).
        return await transaction.SaveAndRunAsync(db, () => workflow.SubmitAsync(CourseWorkflow.Type, course.Id, cancellationToken), cancellationToken);
    }

    public async Task<Result<TrainingCourseViewDto>> Handle(StartTrainingCourseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCourseAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        if (loaded.Value.Status != TrainingCourseStatus.Approved) return TrainingErrors.CourseNotRunning;
        loaded.Value.Start();
        await db.SaveChangesAsync(cancellationToken);
        return await CourseViewAsync(loaded.Value, cancellationToken);
    }

    public async Task<Result<TrainingCourseViewDto>> Handle(CompleteTrainingCourseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCourseAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var course = loaded.Value;
        if (course.Status != TrainingCourseStatus.In_Progress) return TrainingErrors.CourseNotRunning;
        var detail = await db.TrainingCourseDetails.FirstAsync(d => d.TrainingCourseId == course.Id, cancellationToken);
        detail.SetActualCost(command.ActualCost);
        course.Complete();
        await db.SaveChangesAsync(cancellationToken);
        return await CourseViewAsync(course, cancellationToken);
    }

    public async Task<Result<TrainingCourseViewDto>> Handle(CancelTrainingCourseCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadCourseAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var course = loaded.Value;
        if (course.Status is not (TrainingCourseStatus.Draft or TrainingCourseStatus.Approved)) return TrainingErrors.CourseLocked;
        course.Cancel();
        db.RecordAccess(CourseWorkflow.Type, course.Id, "Cancel", new { reason = command.Reason.Trim() });
        await db.SaveChangesAsync(cancellationToken);
        return await CourseViewAsync(course, cancellationToken);
    }

    // ---- Ghi danh ----

    public async Task<Result<TrainingEnrollmentViewDto>> Handle(EnrollCommand command, CancellationToken cancellationToken)
    {
        var course = await db.TrainingCourses.FirstOrDefaultAsync(c => c.Id == command.TrainingCourseId, cancellationToken);
        if (course is null) return CommonErrors.ReferenceNotFound(nameof(TrainingCourse), "trainingCourseId");
        if (!course.IsOpen) return TrainingErrors.EnrollmentClosed;
        if (course.Status == TrainingCourseStatus.Pending_Approval) return TrainingErrors.CourseLocked; // danh sách đang trình duyệt
        if (!await humanResource.EmployeeExistsAsync(command.EmployeeId, cancellationToken)
            || !await access.CanAccessAsync(TrainingPermissions.EnrollmentManage, command.EmployeeId, cancellationToken)) // C16: chỉ cử người trong phạm vi
            return CommonErrors.ReferenceNotFound("Employee", "employeeId");
        var active = from e in db.TrainingEnrollments
                     join s in db.TrainingEnrollmentStates on e.Id equals s.TrainingEnrollmentId
                     where e.EmployeeId == command.EmployeeId && s.Status != TrainingEnrollmentStateStatus.Withdrawn
                     select e;
        if (await active.AnyAsync(e => e.TrainingCourseId == course.Id, cancellationToken)) return TrainingErrors.EnrollmentDuplicate; // FR-TRN-003
        // FR-TRN-003: cảnh báo trùng lịch với khóa khác (không chặn).
        var others = await (from e in active
                            join c in db.TrainingCourses on e.TrainingCourseId equals c.Id
                            where c.Status != TrainingCourseStatus.Cancelled && c.StartAt < course.EndAt && course.StartAt < c.EndAt
                            select c.Code).ToListAsync(cancellationToken);
        var enrollment = TrainingEnrollment.Create(course.CompanyId, course.Id, command.EmployeeId);
        db.TrainingEnrollments.Add(enrollment);
        db.TrainingEnrollmentStates.Add(TrainingEnrollmentState.Create(course.CompanyId, enrollment.Id));
        db.LockForUpdate(course); // hai lệnh ghi danh cùng người song song: tuần tự hóa theo khóa học
        await db.SaveChangesAsync(cancellationToken);
        return await views.EnrollmentAsync(enrollment, others.Select(code => Texts.F("Trùng lịch với khóa {0}", code)).ToList(), cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitEnrollmentCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await db.TrainingEnrollments.FirstOrDefaultAsync(e => e.Id == command.Id, cancellationToken);
        if (enrollment is null || !await access.CanAccessAsync(TrainingPermissions.CourseSubmit, enrollment.EmployeeId, cancellationToken)) // C16
            return CommonErrors.NotFound(nameof(TrainingEnrollment));
        var version = db.CheckAndTrackVersion(enrollment, command.RowVersion); // B6: If-Match, lệch → 412
        if (version.IsFailure) return version.Error;
        var state = await db.TrainingEnrollmentStates.AsNoTracking().FirstAsync(s => s.TrainingEnrollmentId == enrollment.Id, cancellationToken);
        if (state.Status != TrainingEnrollmentStateStatus.Pending) return TrainingErrors.EnrollmentNotPending;
        var course = await db.TrainingCourses.AsNoTracking().FirstAsync(c => c.Id == enrollment.TrainingCourseId, cancellationToken);
        if (!course.IsRunning) return TrainingErrors.CourseNotRunning; // khóa nháp: duyệt cùng khóa học
        db.LockForUpdate(enrollment); // hai lần trình song song cùng phiên bản: lần sau nhận 412
        // B2: tăng phiên bản ghi danh + mở quy trình SYS trong cùng một giao dịch.
        return await transaction.SaveAndRunAsync(db, () => workflow.SubmitAsync(EnrollmentWorkflow.Type, enrollment.Id, cancellationToken), cancellationToken);
    }

    public async Task<Result<TrainingEnrollmentViewDto>> Handle(WithdrawEnrollmentCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await db.TrainingEnrollments.FirstOrDefaultAsync(e => e.Id == command.Id, cancellationToken);
        if (enrollment is null || !await access.CanAccessAsync(TrainingPermissions.EnrollmentManage, enrollment.EmployeeId, cancellationToken)) // C16
            return CommonErrors.NotFound(nameof(TrainingEnrollment));
        var version = db.CheckAndTrackVersion(enrollment, command.RowVersion); // B6: If-Match, lệch → 412
        if (version.IsFailure) return version.Error;
        var course = await db.TrainingCourses.FirstAsync(c => c.Id == enrollment.TrainingCourseId, cancellationToken);
        if (course.Status == TrainingCourseStatus.Pending_Approval) return TrainingErrors.CourseLocked;
        var state = await db.TrainingEnrollmentStates.FirstAsync(s => s.TrainingEnrollmentId == enrollment.Id, cancellationToken);
        state.Withdraw(command.Reason);
        db.LockForUpdate(enrollment); // Row_Version của ghi danh là ETag của học viên – tăng để bên đang giữ bản cũ nhận 412
        await db.SaveChangesAsync(cancellationToken);
        return await views.EnrollmentAsync(enrollment, [], cancellationToken);
    }

    public async Task<Result<TrainingEnrollmentViewDto>> Handle(RecordEnrollmentResultCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadEnrollmentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var enrollment = loaded.Value;
        enrollment.RecordResult(command.Attendance, command.Completion, command.Assessment, command.AssessmentNote);
        await db.SaveChangesAsync(cancellationToken);
        return await views.EnrollmentAsync(enrollment, [], cancellationToken);
    }

    public async Task<Result<TrainingEnrollmentViewDto>> Handle(RecordEnrollmentCredentialCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadEnrollmentAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var enrollment = loaded.Value;
        if (!enrollment.Passed) return TrainingErrors.NotPassed;
        // C16 (chốt 2026-12-12): đã có hồ sơ CER → chỉ ghi lại khi hồ sơ đó bị từ chối xác minh.
        var previous = enrollment.EmployeeCredentialId;
        var previousRejected = previous is { } previousId
                               && await credentials.GetCredentialVerificationStatusAsync(previousId, cancellationToken) == "Rejected";
        if (previous is not null && !previousRejected) return TrainingErrors.CredentialRecorded;
        var detail = await db.TrainingCourseDetails.AsNoTracking().FirstAsync(d => d.TrainingCourseId == enrollment.TrainingCourseId, cancellationToken);
        if (detail.CredentialTypeId is not { } typeId) return TrainingErrors.CourseNoCredential;
        // B3: hồ sơ CER + liên kết ghi danh trong cùng một giao dịch – lỗi ở bước nào cũng hoàn tác cả hai (không còn hồ sơ mồ côi);
        // thử lại sau khi đã ghi thì Row_Version (If-Match) đã đổi → 412, và CER dùng lại hồ sơ cùng số giấy (không tạo trùng).
        return await transaction.RunAsync<TrainingEnrollmentViewDto>(db, async () =>
        {
            // SQ09, BR-CER-01: chuyển sang CER ở trạng thái chờ xác minh – không tự coi là hợp lệ.
            var created = await credentials.RecordTrainingCredentialAsync(new TrainingCredentialInput(enrollment.EmployeeId, typeId, command.Number,
                command.Issuer, command.ValidFrom, command.ValidTo, command.NoExpiry, command.DocumentId), cancellationToken);
            if (created.IsFailure) return created.Error;
            enrollment.LinkCredential(created.Value, previousRejected);
            if (previousRejected) db.RecordAccess(EnrollmentWorkflow.Type, enrollment.Id, "Credential_Rerecord", new { previous, current = created.Value });
            await db.SaveChangesAsync(cancellationToken);
            return await views.EnrollmentAsync(enrollment, [], cancellationToken);
        }, cancellationToken);
    }

    // ---- Báo cáo (API-TRN-06) ----

    public async Task<Result<TrainingReportDto>> Handle(GetTrainingReportQuery query, CancellationToken cancellationToken)
    {
        if (query.To < query.From) return Error.Validation("to", "To phải không trước From.");
        var from = EmsTime.StartOfLocalDayUtc(query.From);
        var to = EmsTime.StartOfLocalDayUtc(query.To.AddDays(1));
        var courses = await db.TrainingCourses.AsNoTracking().Where(c => c.StartAt >= from && c.StartAt < to).ToListAsync(cancellationToken);
        var ids = courses.Select(c => c.Id).ToList();
        var details = await db.TrainingCourseDetails.AsNoTracking().Where(d => ids.Contains(d.TrainingCourseId)).ToDictionaryAsync(d => d.TrainingCourseId,
            cancellationToken);
        var enrollments = await (from e in db.TrainingEnrollments.AsNoTracking()
                                 join s in db.TrainingEnrollmentStates.AsNoTracking() on e.Id equals s.TrainingEnrollmentId
                                 where ids.Contains(e.TrainingCourseId) && s.Status != TrainingEnrollmentStateStatus.Withdrawn
                                 select e).ToListAsync(cancellationToken);
        var costs = courses.Where(c => c.Status != TrainingCourseStatus.Cancelled && details.GetValueOrDefault(c.Id)?.CurrencyCode is not null)
            .GroupBy(c => details[c.Id].CurrencyCode!).OrderBy(g => g.Key)
            .Select(g => new TrainingCostDto(g.Key, g.Sum(c => c.BudgetAmount ?? 0), g.Sum(c => details[c.Id].ActualCost ?? 0))).ToList();
        return new TrainingReportDto(query.From, query.To, clock.GetUtcNow(),
            Texts.T("Khóa học bắt đầu trong kỳ; ghi danh chưa rút tên. Tham gia, hoàn thành, đạt và có chứng chỉ ghi nhận là các kết quả riêng (BR-CER-01); chứng chỉ ghi nhận còn phải xác minh ở CER. Chi phí theo từng tiền tệ, không quy đổi, không gồm khóa đã hủy."),
            courses.GroupBy(c => c.Status.ToString()).OrderBy(g => g.Key).Select(g => new TrainingCountDto(g.Key, g.Count())).ToList(),
            enrollments.Count, enrollments.Count(e => e.AttendanceResult is "Attended" or "Partial"), enrollments.Count(e => e.CompletionResult == "Completed"),
            enrollments.Count(e => e.Passed), enrollments.Count(e => e.EmployeeCredentialId is not null), costs,
            await db.TrainingNeeds.CountAsync(n => n.Status == TrainingNeedStatus.Open, cancellationToken));
    }

    private async Task<Result> CheckCredentialTypeAsync(Guid? typeId, CancellationToken cancellationToken)
    {
        if (typeId is not { } id) return Result.Success();
        var type = await credentials.GetCredentialTypeAsync(id, cancellationToken);
        return type is { IsActive: true } ? Result.Success() : CommonErrors.ReferenceNotFound("Credential_Type", "credentialTypeId");
    }

    private async Task<Result<TrainingCourse>> LoadCourseAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var course = await db.TrainingCourses.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (course is null) return CommonErrors.NotFound(nameof(TrainingCourse));
        var version = db.CheckAndTrackVersion(course, rowVersion);
        return version.IsFailure ? version.Error : course;
    }

    /// <summary>Kết quả chỉ ghi cho học viên đã được duyệt cử đi học, khi khóa học đang diễn ra hoặc đã kết thúc.</summary>
    private async Task<Result<TrainingEnrollment>> LoadEnrollmentAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var enrollment = await db.TrainingEnrollments.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (enrollment is null || !await access.CanAccessAsync(TrainingPermissions.EnrollmentManage, enrollment.EmployeeId, cancellationToken)) // C16
            return CommonErrors.NotFound(nameof(TrainingEnrollment));
        var version = db.CheckAndTrackVersion(enrollment, rowVersion);
        if (version.IsFailure) return version.Error;
        var state = await db.TrainingEnrollmentStates.AsNoTracking().FirstAsync(s => s.TrainingEnrollmentId == id, cancellationToken);
        if (state.Status != TrainingEnrollmentStateStatus.Approved) return TrainingErrors.EnrollmentNotApproved;
        var course = await db.TrainingCourses.AsNoTracking().FirstAsync(c => c.Id == enrollment.TrainingCourseId, cancellationToken);
        return course.AcceptsResults ? enrollment : TrainingErrors.CourseNotRunning;
    }
}

/// <summary>
/// Khóa học + danh sách là hồ sơ nguồn SYS (Resource_Type "Training_Course", API-TRN-05): duyệt → Approved, học viên chờ duyệt → Approved;
/// khác → Draft. Phiên bản = mã băm kế hoạch + danh sách (BR-WF-01); người lập = người lập khóa học; hạn mức = dự toán.
/// </summary>
internal sealed class CourseWorkflow(ITrainingDbContext db, TimeProvider clock, ILogger<CourseWorkflow> logger) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Training_Course";

    public string ResourceType => Type;

    private async Task<(string Version, List<TrainingEnrollmentState> Pending)> VersionAsync(TrainingCourse course, bool track, CancellationToken cancellationToken)
    {
        var detail = await db.TrainingCourseDetails.AsNoTracking().FirstAsync(d => d.TrainingCourseId == course.Id, cancellationToken);
        var enrollmentIds = db.TrainingEnrollments.Where(e => e.TrainingCourseId == course.Id).Select(e => e.Id);
        var states = db.TrainingEnrollmentStates.Where(s => enrollmentIds.Contains(s.TrainingEnrollmentId) && s.Status == TrainingEnrollmentStateStatus.Pending);
        var pending = await (track ? states : states.AsNoTracking()).ToListAsync(cancellationToken);
        return (CourseViews.VersionOf(course, detail, pending.Select(s => s.TrainingEnrollmentId)), pending);
    }

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var course = await db.TrainingCourses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == resourceId, cancellationToken);
        if (course is null) return CommonErrors.NotFound(nameof(TrainingCourse));
        if (course.Status != TrainingCourseStatus.Pending_Approval) return TrainingErrors.CourseLocked;
        return new WorkflowResourceSnapshot((await VersionAsync(course, false, cancellationToken)).Version, course.CreatedByUserId, course.BudgetAmount);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var course = await db.TrainingCourses.FirstOrDefaultAsync(c => c.Id == completion.ResourceId, cancellationToken);
        if (course is null || course.Status != TrainingCourseStatus.Pending_Approval) return;
        var (version, pending) = await VersionAsync(course, true, cancellationToken);
        if (completion.Outcome == WorkflowOutcome.Approved && version == completion.ResourceVersion)
        {
            course.Approve();
            foreach (var state in pending) state.Approve(clock.GetUtcNow());
        }
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Khóa học {CourseId} đổi sau khi trình (quy trình {InstanceId}).", course.Id, completion.InstanceId);
            course.ReturnToDraft();
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Học viên thêm sau khi khóa học đã duyệt (Resource_Type "Training_Enrollment"): duyệt → Approved; khác → rút tên (lý do: không được duyệt).</summary>
internal sealed class EnrollmentWorkflow(ITrainingDbContext db, TimeProvider clock) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Training_Enrollment";

    public string ResourceType => Type;

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var enrollment = await db.TrainingEnrollments.AsNoTracking().FirstOrDefaultAsync(e => e.Id == resourceId, cancellationToken);
        if (enrollment is null) return CommonErrors.NotFound(nameof(TrainingEnrollment));
        var state = await db.TrainingEnrollmentStates.AsNoTracking().FirstAsync(s => s.TrainingEnrollmentId == enrollment.Id, cancellationToken);
        if (state.Status != TrainingEnrollmentStateStatus.Pending) return TrainingErrors.EnrollmentNotPending;
        return new WorkflowResourceSnapshot($"{enrollment.Id:N}|{enrollment.TrainingCourseId:N}|{enrollment.EmployeeId:N}", enrollment.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var state = await db.TrainingEnrollmentStates.FirstOrDefaultAsync(s => s.TrainingEnrollmentId == completion.ResourceId, cancellationToken);
        if (state is null || state.Status != TrainingEnrollmentStateStatus.Pending) return;
        if (completion.Outcome == WorkflowOutcome.Approved) state.Approve(clock.GetUtcNow());
        else state.Withdraw("Không được duyệt cử đi học");
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Cổng TRN cho CER: khóa học chưa kết thúc cấp các loại chứng chỉ (FR-CER-005).</summary>
internal sealed class TrainingModuleApi(ITrainingDbContext db) : ITrainingModuleApi
{
    public async Task<IReadOnlyList<OpenCourseInfo>> GetOpenCoursesAsync(IReadOnlyCollection<Guid> credentialTypeIds, CancellationToken cancellationToken = default)
    {
        if (credentialTypeIds.Count == 0) return [];
        var ids = credentialTypeIds.ToList();
        return await (from c in db.TrainingCourses.AsNoTracking()
                      join d in db.TrainingCourseDetails.AsNoTracking() on c.Id equals d.TrainingCourseId
                      where d.CredentialTypeId != null && ids.Contains(d.CredentialTypeId.Value)
                            && c.Status != TrainingCourseStatus.Completed && c.Status != TrainingCourseStatus.Cancelled
                      orderby c.StartAt
                      select new OpenCourseInfo(c.Id, c.Code, c.Name, c.StartAt, c.Status.ToString(), d.CredentialTypeId!.Value)).ToListAsync(cancellationToken);
    }
}
