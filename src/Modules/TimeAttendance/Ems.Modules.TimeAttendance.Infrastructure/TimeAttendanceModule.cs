using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.Attendances;
using Ems.Modules.TimeAttendance.Application.Leaves;
using Ems.Modules.TimeAttendance.Application.Shifts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.Modules.TimeAttendance.Infrastructure.Persistence;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.TimeAttendance.Infrastructure;

/// <summary>TIME · Chấm công và nghỉ phép (schema Attendance). Endpoint theo danh mục API-TIME (sổ 06) và các tài nguyên đi kèm.</summary>
public sealed class TimeAttendanceModule : IModule
{
    private const string Prefix = ModuleExtensions.ApiPrefix;

    public string Code => "TIME";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<TimeDbContext>(configuration, TimeDbContext.SchemaName);
        services.AddDataCorrection<TimeDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<ITimeDbContext>(sp => sp.GetRequiredService<TimeDbContext>());
        services.AddTimeAttendanceApplication();
        services.AddOptions<TimeOptions>().Bind(configuration.GetSection(TimeOptions.SectionName));
        services.AddOptions<Application.MobilePunches.MapsOptions>().Bind(configuration.GetSection(Application.MobilePunches.MapsOptions.SectionName));
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, TimeClockMonitorJob>();
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, TimeClockPullJob>();
        services.AddScoped<Application.TimeClocks.ITimeClockConnector, TimeClocks.ZkTcpConnector>();
        // Chấm công khuôn mặt (2026-12-06): OpenCV YuNet + SFace chạy trong tiến trình API – một bản dùng chung (nạp mô hình một lần).
        services.AddOptions<Faces.FaceModelOptions>().Bind(configuration.GetSection(Faces.FaceModelOptions.SectionName));
        services.AddSingleton<Application.MobilePunches.IFaceAnalyzer, Faces.OpenCvFaceAnalyzer>();
        services.AddHealthChecks().AddCheck<Faces.FaceModelsHealthCheck>("face-models",
            Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded, tags: ["ready"]);
    }

    /// <summary>Giao thức đẩy của máy chấm công ZKTeco ở /iclock (chốt 2026-11-14).</summary>
    public void MapPublicEndpoints(IEndpointRouteBuilder app) => TimeClockEndpoints.MapDevice(app);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        TimeClockEndpoints.MapAdmin(api);
        RosterEndpoints.Map(api);
        MobilePunchEndpoints.Map(api);
        FacePunchEndpoints.Map(api); // chấm công khuôn mặt (2026-12-06)

        var shifts = api.MapResource("Work_Shift", "TIME");
        shifts.MapGet("/", async ([AsParameters] PageQueryParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListWorkShiftsQuery(p.ToPageRequest(), p.Search), ct)).ToOk(http))
            .WithSummary("FR-TIME-001 · Danh mục ca");
        shifts.MapPost("/", async (SaveWorkShiftRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateWorkShiftCommand(b.Code, b.Name, b.StartTime, b.EndTime, b.CrossesMidnight, b.BreakMinutes), ct))
                .ToCreated(http, s => $"{Prefix}/Work_Shift/{s.Id}"))
            .WithSummary("FR-TIME-001 · Tạo ca (thường/qua đêm, nghỉ giữa ca)");
        shifts.MapPatch("/{id:guid}", (Guid id, SaveWorkShiftRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateWorkShiftCommand(id, v, b.Code, b.Name, b.StartTime, b.EndTime, b.CrossesMidnight, b.BreakMinutes), ct))
            .WithSummary("Sửa ca (If-Match) – giờ ca đã phân không đổi (BR-TIME-01)");

        var assignments = api.MapResource("Shift_Assignment", "TIME");
        assignments.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid? employeeId, [FromQuery(Name = "From")] DateOnly from,
                    [FromQuery(Name = "To")] DateOnly to, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListShiftAssignmentsQuery(employeeId, from, to), ct)).ToOk(http))
            .WithSummary("Lịch làm việc theo người và ngày");
        assignments.MapPost("/", async (AssignShiftsRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AssignShiftsCommand(b.EmployeeIds, b.WorkShiftId, b.FromDate, b.ToDate), ct)).ToOk(http))
            .WithSummary("Phân ca cho nhiều người trong khoảng ngày (bao gồm hai đầu)");
        assignments.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelShiftAssignmentCommand(id, v), ct))
            .WithSummary("Hủy phân ca (If-Match) – không xóa");

        // Chốt 2026-12-11 (TN-14): lịch làm việc cố định theo tuần, gán đồng loạt, tự sinh phân ca.
        var schedules = api.MapResource("Work_Schedule", "TIME");
        schedules.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid? employeeId, [FromQuery(Name = "Department_ID")] Guid? departmentId,
                    [FromQuery(Name = "Include_Ended")] bool? includeEnded, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListWorkSchedulesQuery(employeeId, departmentId, includeEnded ?? false), ct)).ToOk(http))
            .WithSummary("Lịch làm việc cố định (mẫu ca theo tuần) đang áp dụng");
        schedules.MapGet("/Patterns", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListSchedulePatternsQuery(), ct)).ToOk(http))
            .WithSummary("Mẫu ca đang dùng (để chọn khi gán lịch cố định)");
        schedules.MapPost("/", async (AssignWorkScheduleRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AssignWorkScheduleCommand(b.EmployeeIds, b.DepartmentId, b.RotationPatternId, b.From, b.To), ct)).ToOk(http))
            .WithSummary("Gán lịch cố định cho nhiều người hoặc cả khoa/phòng; sinh phân ca tới 92 ngày tới");
        schedules.MapPost("/{id:guid}/End", (Guid id, EndWorkScheduleRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new EndWorkScheduleCommand(id, v, b.LastDay), ct))
            .WithSummary("Kết thúc lịch cố định (If-Match) – không xóa, không hủy phân ca đã sinh");
        schedules.MapPost("/Generate", async (GenerateScheduledShiftsRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GenerateScheduledShiftsCommand(b.From, b.To, b.EmployeeIds, b.DepartmentId), ct)).ToOk(http))
            .WithSummary("Sinh phân ca theo lịch cố định trong khoảng ngày (không ghi đè phân ca đã có)");

        var raw = api.MapResource("Attendance_Raw", "TIME");
        raw.MapPost("/Import", async (ImportRawRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new ImportAttendanceRawCommand(b.Source, b.Events ?? []), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                return result.Value.Created > 0 ? TypedResults.Created((string?)null, result.Value) : (IResult)TypedResults.Ok(result.Value);
            })
            .WithSummary("API-TIME-09 · Nhận lô lượt chấm công (201 có lượt mới / 200 toàn trùng; xung đột liệt kê, không ghi đè)");
        raw.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid employeeId, [FromQuery(Name = "From")] DateTimeOffset from,
                    [FromQuery(Name = "To")] DateTimeOffset to, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListAttendanceRawQuery(employeeId, from, to), ct)).ToOk(http))
            .WithSummary("FR-TIME-002 · Lượt gốc của nhân viên");

        var periods = api.MapResource("Attendance_Period", "TIME");
        periods.MapGet("/", async ([FromQuery(Name = "Code")] string? code, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListAttendancePeriodsQuery(code), ct)).ToOk(http))
            .WithSummary("Kỳ công và các phiên bản");
        periods.MapPost("/", async (CreateAttendancePeriodRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateAttendancePeriodCommand(b.Code, b.StartDate, b.EndDate), ct)).ToCreated(http, p => $"{Prefix}/Attendance_Period/{p.Id}"))
            .WithSummary("Tạo kỳ công (phiên bản 1, Open)");
        periods.MapPost("/{id:guid}/Calculate", async (Guid id, CalculateRequest? b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CalculateAttendancePeriodCommand(id, b?.EmployeeId), ct)).ToOk(http))
            .WithSummary("FR-TIME-003 · Tính/tính lại công kỳ đang mở (CL03 Attendance_Recalculate)");
        periods.MapPost("/{id:guid}/Close", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CloseAttendancePeriodCommand(id, v), ct))
            .WithSummary("API-TIME-07 · Khóa kỳ có kiểm tra điều kiện (200/409, If-Match)");
        periods.MapPost("/{id:guid}/Unlock", (Guid id, ReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UnlockAttendancePeriodCommand(id, v, b.Reason), ct))
            .WithSummary("FR-TIME-007 · Mở khóa có quyền và lý do → phiên bản mới (If-Match)");

        var attendance = api.MapResource("Attendance", "TIME");
        attendance.MapGet("/", async ([AsParameters] AttendanceListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListAttendancesQuery(p.ToPageRequest(), p.PeriodId, p.EmployeeId, p.From, p.To, p.Status, p.Search, p.EmployeeIds, p.DepartmentId), ct)).ToOk(http))
            .WithSummary("API-TIME-01 · Công ngày trong phạm vi quyền");
        attendance.MapGet("/My_Department", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetMyDepartmentQuery(), ct)).ToOk(http))
            .WithSummary("Đơn vị công tác chính hôm nay của người đang đăng nhập – bảng công đặt sẵn bộ lọc khoa (đổi được)");
        attendance.MapGet("/Grid", async ([AsParameters] AttendanceGridParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(p.ToQuery(export: false), ct)).ToOk(http))
            .WithSummary("Bảng công dạng lưới theo kỳ hoặc khoảng ngày (≤ 62 ngày, ngày chưa tính kỳ được tạm tính): mỗi dòng một nhân viên, mỗi ô một ngày (chỉ hiển thị)");
        attendance.MapGet("/Grid/File", async ([AsParameters] AttendanceGridParameters p, [FromQuery(Name = "Format")] string? format, ISender sender,
                HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format ?? "xlsx", out var file) || file is not { } f) return ReportFiles.Invalid(http);
                var result = await sender.Send(p.ToQuery(export: true), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                var grid = result.Value;
                return ReportFiles.File(http, f, () => AttendanceGridDocument.Csv(grid), () => AttendanceGridDocument.Build(grid),
                    $"bang-cong-luoi-{grid.PeriodCode ?? $"{grid.StartDate:yyyyMMdd}-{grid.EndDate:yyyyMMdd}"}");
            })
            .WithSummary("Tải bảng công dạng lưới của kỳ (Format=xlsx|pdf|csv) – mỗi dòng một nhân viên, mỗi cột một ngày, ký hiệu ✓ M T V P NT");
        attendance.MapPost("/", async (CreateManualAttendanceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateManualAttendanceCommand(b.EmployeeId, b.WorkDate, b.WorkedMinutes), ct))
                .ToCreated(http, a => $"{Prefix}/Attendance/{a.Id}"))
            .WithSummary("API-TIME-02 · Công nhập tay (nháp) – vd công tác, không có lượt máy");
        attendance.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetAttendanceQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-TIME-03 · Chi tiết: muộn/sớm, giờ ngoài ca, lượt đã ghép, giải trình");
        attendance.MapPatch("/{id:guid}", (Guid id, UpdateManualAttendanceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateManualAttendanceCommand(id, v, b.WorkedMinutes), ct))
            .WithSummary("API-TIME-04 · Sửa công nhập tay còn nháp (If-Match); công từ lượt chỉ đổi qua giải trình");
        attendance.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitAttendanceCommand(id), ct)))
            .WithSummary("API-TIME-05 · Trình xác nhận công nhập tay qua SYS (202)");
        attendance.MapGet("/Report", async ([FromQuery(Name = "Attendance_Period_ID")] Guid periodId, [FromQuery(Name = "Format")] string? format,
                    ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                // Tải tệp (csv/xlsx/pdf) đều qua cờ xuất của truy vấn → ghi nhật ký xuất như CSV trước đây.
                var result = await sender.Send(new GetAttendanceReportQuery(periodId, file is not null), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                if (file is not { } f) return Results.Ok(result.Value);
                if (f == ExportFormat.Csv)
                    return Results.File(AttendanceReportCsv.Write(result.Value), "text/csv; charset=utf-8",
                        $"bang-cong-{result.Value.Code}-v{result.Value.VersionNumber}.csv");
                return ReportFiles.File(http, f, () => AttendanceReportCsv.Write(result.Value), () => AttendanceReportDocument.Build(result.Value),
                    $"bang-cong-{result.Value.Code}-v{result.Value.VersionNumber}");
            })
            .WithSummary("API-TIME-06 · Bảng công tổng hợp theo nhân viên của một phiên bản kỳ (Format=json|csv|xlsx|pdf)");
        attendance.MapPost("/{id:guid}/Adjustments", async (Guid id, CreateAdjustmentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                AttendanceStatus? status = null;
                if (!string.IsNullOrWhiteSpace(b.Status))
                {
                    if (!Enum.TryParse<AttendanceStatus>(b.Status.Trim(), true, out var parsed) || !Enum.IsDefined(parsed))
                        return ProblemFactory.ToResult(http, Error.Validation("status", Texts.F("Giá trị phải là một trong: {0}.", string.Join(", ", Enum.GetNames<AttendanceStatus>()))));
                    status = parsed;
                }
                return (await sender.Send(new CreateAttendanceAdjustmentCommand(id, b.Reason, new AdjustmentValue(b.WorkedMinutes, b.ApprovedOvertimeMinutes, status)), ct))
                    .ToCreated(http, j => $"{Prefix}/Attendance/{id}");
            })
            .Produces<AttendanceAdjustmentDto>(StatusCodes.Status201Created)
            .WithSummary("FR-TIME-005/006 · Giải trình/đề nghị điều chỉnh công hoặc giờ làm thêm (nháp)");

        var adjustments = api.MapResource("Attendance_Adjustment", "TIME");
        adjustments.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitAttendanceAdjustmentCommand(id), ct)))
            .WithSummary("FR-TIME-006 · Trình duyệt giải trình qua SYS (202); duyệt xong công được tính lại");

        var leaves = api.MapResource("Leave_Request", "TIME");
        leaves.MapGet("/", async ([AsParameters] LeaveListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListLeaveRequestsQuery(p.ToPageRequest(), p.EmployeeId, p.Status, p.PendingApproval, p.Search, p.OnDate), ct)).ToOk(http))
            .WithSummary("Đơn nghỉ trong phạm vi quyền");
        leaves.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new ListLeaveRequestsQuery(new PageRequest(1, 1), null, null, Id: id), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                return result.Value.Items.FirstOrDefault() is { } leave
                    ? Results.Ok(leave)
                    : ProblemFactory.ToResult(http, CommonErrors.NotFound("Leave_Request"));
            })
            .Produces<LeaveRequestListItemDto>()
            .WithSummary("Một đơn nghỉ trong phạm vi quyền (404 nếu không có hoặc ngoài phạm vi)");
        leaves.MapPost("/", async (SaveLeaveRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateLeaveRequestCommand(b.EmployeeId, b.Type, b.StartAt, b.EndAt, b.Reason), ct))
                .ToCreated(http, l => $"{Prefix}/Leave_Request/{l.Id}"))
            .WithSummary("API-TIME-08 · Tạo đơn nghỉ (nháp); trùng thời gian → 409");
        leaves.MapPatch("/{id:guid}", (Guid id, SaveLeaveRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateLeaveRequestCommand(id, v, b.Type, b.StartAt, b.EndAt, b.Reason), ct))
            .WithSummary("Sửa đơn nháp (If-Match)");
        leaves.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitLeaveRequestCommand(id), ct)))
            .WithSummary("FR-TIME-004 · Trình duyệt đơn nghỉ (202) – kiểm tra quỹ phép");
        leaves.MapPost("/{id:guid}/Cancel", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var version = ETag.ReadIfMatch(http.Request);
                if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
                var result = await sender.Send(new CancelLeaveRequestCommand(id, version.Value), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                return result.Value.Workflow is null ? TypedResults.Ok(result.Value) : (IResult)TypedResults.Accepted((string?)null, result.Value);
            })
            .WithSummary("FR-TIME-004 · Hủy: nháp → hủy ngay (200); đã duyệt → trình hủy qua SYS (202), duyệt xong mới hoàn quỹ");
        leaves.MapGet("/Balance", async ([FromQuery(Name = "Employee_ID")] Guid employeeId, [FromQuery(Name = "Year")] int? year, ISender sender,
                    HttpContext http, CancellationToken ct) => (await sender.Send(new GetLeaveBalanceQuery(employeeId, year), ct)).ToOk(http))
            .WithSummary("FR-TIME-004 · Quỹ phép trong năm (định mức, đã dùng, đang chờ, còn lại)");
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
}

/// <summary>Bảng công lưới (2026-12-11): theo kỳ (Attendance_Period_ID) hoặc khoảng ngày From/To; lọc khoa, nhiều nhân viên, từ khóa.</summary>
internal sealed class AttendanceGridParameters
{
    [FromQuery(Name = "Attendance_Period_ID")] public Guid? PeriodId { get; set; }
    [FromQuery(Name = "From")] public DateOnly? From { get; set; }
    [FromQuery(Name = "To")] public DateOnly? To { get; set; }
    [FromQuery(Name = "Search")] public string? Search { get; set; }
    [FromQuery(Name = "Department_ID")] public Guid? DepartmentId { get; set; }
    [FromQuery(Name = "Employee_ID")] public Guid[]? EmployeeIds { get; set; }
    [FromQuery(Name = "Page_Number")] public int? PageNumber { get; set; }
    [FromQuery(Name = "Page_Size")] public int? PageSize { get; set; }

    public GetAttendanceGridQuery ToQuery(bool export) =>
        new(PeriodId, Search, export ? null : PageNumber, export ? null : PageSize, DepartmentId, export, From, To, EmployeeIds);
}

internal sealed class AttendanceListParameters : PageQueryParameters
{
    [FromQuery(Name = "Employee_IDs")] public Guid[]? EmployeeIds { get; set; }
    [FromQuery(Name = "Department_ID")] public Guid? DepartmentId { get; set; }
    [FromQuery(Name = "Attendance_Period_ID")] public Guid? PeriodId { get; set; }
    [FromQuery(Name = "Employee_ID")] public Guid? EmployeeId { get; set; }
    [FromQuery(Name = "From")] public DateOnly? From { get; set; }
    [FromQuery(Name = "To")] public DateOnly? To { get; set; }
    [FromQuery(Name = "Status")] public AttendanceStatus? Status { get; set; }
}

internal sealed class LeaveListParameters : PageQueryParameters
{
    [FromQuery(Name = "Employee_ID")] public Guid? EmployeeId { get; set; }
    [FromQuery(Name = "Status")] public LeaveRequestStatus? Status { get; set; }
    /// <summary>true = chỉ đơn đang chờ duyệt; false = bỏ đơn đang chờ duyệt (kết hợp Status=Draft = nháp chưa trình).</summary>
    [FromQuery(Name = "Pending_Approval")] public bool? PendingApproval { get; set; }
    [FromQuery(Name = "On_Date")] public DateOnly? OnDate { get; set; }
}
