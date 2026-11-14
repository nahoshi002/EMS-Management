using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.TimeAttendance.Application.Rosters;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Ems.Modules.TimeAttendance.Infrastructure;

/// <summary>Phân ca bệnh viện (chốt 2026-11-14): thuộc tính ca, mẫu xoay ca, định biên, bảng phân ca, đổi ca / làm thay.</summary>
internal static class RosterEndpoints
{
    private const string Prefix = ModuleExtensions.ApiPrefix;

    public static void Map(IEndpointRouteBuilder api)
    {
        var settings = api.MapResource("Work_Shift_Setting", "TIME");
        settings.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListShiftSettingsQuery(), ct)).ToOk(http))
            .WithSummary("Ca kèm thuộc tính phân ca (ca làm/ca trực, ca đêm, nghỉ tối thiểu sau ca)");
        settings.MapPut("/", async (SaveShiftSettingRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SaveShiftSettingCommand(b.WorkShiftId, b.Kind, b.IsNight, b.RestAfterMinutes), ct)).ToOk(http))
            .WithSummary("Khai báo thuộc tính phân ca của một ca (tạo hoặc sửa)");

        var patterns = api.MapResource("Rotation_Pattern", "TIME");
        patterns.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListRotationPatternsQuery(), ct)).ToOk(http))
            .WithSummary("Mẫu xoay ca");
        patterns.MapPost("/", async (SaveRotationPatternRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateRotationPatternCommand(b.Code, b.Name, b.Days ?? []), ct)).ToCreated(http, x => $"{Prefix}/Rotation_Pattern/{x.Pattern.Id}"))
            .WithSummary("Tạo mẫu xoay ca: mảng mã ca theo ngày của chu kỳ, null = nghỉ");
        patterns.MapPatch("/{id:guid}", (Guid id, SaveRotationPatternRequest b, [FromQuery(Name = "Active")] bool? active, ISender sender, HttpContext http,
                CancellationToken ct) => sender.SendVersionedAsync(http, v => new UpdateRotationPatternCommand(id, v, b.Name, b.Days ?? [], active ?? true), ct))
            .WithSummary("Sửa mẫu (If-Match); Active=false để ngừng");

        var requirements = api.MapResource("Staffing_Requirement", "TIME");
        requirements.MapGet("/", async ([FromQuery(Name = "Department_ID")] Guid? departmentId, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListStaffingRequirementsQuery(departmentId), ct)).ToOk(http))
            .WithSummary("Định biên tối thiểu theo khoa, ca, chức danh, thứ");
        requirements.MapPost("/", async (SaveStaffingRequirementRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateStaffingRequirementCommand(b.DepartmentId, b.WorkShiftId, b.PositionId, b.MinCount, b.DaysOfWeek), ct))
                .ToCreated(http, x => $"{Prefix}/Staffing_Requirement/{x.Id}"))
            .WithSummary("Thêm định biên");
        requirements.MapPatch("/{id:guid}", (Guid id, SaveStaffingRequirementRequest b, [FromQuery(Name = "Active")] bool? active, ISender sender,
                HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateStaffingRequirementCommand(id, v, b.WorkShiftId, b.PositionId, b.MinCount, b.DaysOfWeek,
                    active ?? true), ct))
            .WithSummary("Sửa định biên (If-Match); Active=false để ngừng");

        var rosters = api.MapResource("Roster", "TIME");
        rosters.MapGet("/", async ([FromQuery(Name = "Department_ID")] Guid? departmentId, [FromQuery(Name = "From")] DateOnly? from,
                [FromQuery(Name = "To")] DateOnly? to, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListRostersQuery(departmentId, from, to), ct)).ToOk(http))
            .WithSummary("Bảng phân ca theo khoa, kỳ (mọi phiên bản)");
        rosters.MapPost("/", async (CreateRosterRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateRosterCommand(b.DepartmentId, b.StartDate, b.EndDate), ct)).ToCreated(http, x => $"{Prefix}/Roster/{x.Roster.Id}"))
            .WithSummary("Lập bảng phân ca nháp cho khoa (tối đa 62 ngày, không chồng kỳ đang dùng)");
        rosters.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetRosterQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("Bảng phân ca: nhân viên, ô, phân ca ngoài bảng, vi phạm ràng buộc, thiếu định biên, số ca/ca đêm từng người");
        rosters.MapPut("/{id:guid}/Cells", (Guid id, SetRosterCellsRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SetRosterCellsCommand(id, v, b.Cells ?? []), ct))
            .WithSummary("Đặt/bỏ ô (If-Match) – ca null = nghỉ");
        rosters.MapPost("/{id:guid}/Apply_Pattern", (Guid id, ApplyPatternRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ApplyRotationPatternCommand(id, v, b.RotationPatternId, b.EmployeeIds ?? [], b.CycleStart, b.Offset,
                    b.StaggerEmployees, b.Overwrite), ct))
            .WithSummary("Trải mẫu xoay ca cho nhóm nhân viên (If-Match)");
        rosters.MapPost("/{id:guid}/Generate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new GenerateRosterCommand(id, v), ct))
            .WithSummary("Xếp tự động theo định biên và ràng buộc (If-Match) – giữ ô có sẵn");
        rosters.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitRosterCommand(id), ct)))
            .WithSummary("Trình duyệt qua SYS (202) – chặn khi còn vi phạm ràng buộc; duyệt xong công bố thành phân ca");
        rosters.MapPost("/{id:guid}/New_Version", async (Guid id, NewRosterVersionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new NewRosterVersionCommand(id, b.Reason), ct)).ToCreated(http, x => $"{Prefix}/Roster/{x.Roster.Id}"))
            .WithSummary("Phiên bản mới từ bảng đã công bố (lý do) – duyệt xong thay phân ca của bản trước");
        rosters.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelRosterCommand(id, v), ct))
            .WithSummary("Hủy bảng nháp (If-Match)");

        var swaps = api.MapResource("Shift_Swap_Request", "TIME");
        swaps.MapGet("/Mine", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListMySwapsQuery(), ct)).ToOk(http))
            .WithSummary("Đề nghị đổi ca của tôi (người đề nghị hoặc được đề nghị)");
        swaps.MapGet("/", async ([FromQuery(Name = "Status")] ShiftSwapRequestStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListSwapsQuery(status), ct)).ToOk(http))
            .WithSummary("Đề nghị đổi ca trong phạm vi khoa");
        swaps.MapGet("/Candidates", async ([FromQuery(Name = "Shift_Assignment_ID")] Guid assignmentId, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListSwapCandidatesQuery(assignmentId), ct)).ToOk(http))
            .WithSummary("Đồng nghiệp cùng khoa và ca của họ quanh ngày cần đổi");
        swaps.MapPost("/", async (CreateShiftSwapRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateShiftSwapCommand(b.Type, b.ShiftAssignmentId, b.CounterpartEmployeeId, b.CounterpartAssignmentId, b.Reason), ct))
                .ToCreated(http, x => $"{Prefix}/Shift_Swap_Request/{x.Request.Id}"))
            .WithSummary("Đề nghị đổi ca (Swap) hoặc nhờ làm thay (Cover) – kiểm ràng buộc trước khi gửi đồng nghiệp");
        swaps.MapPost("/{id:guid}/Respond", (Guid id, RespondShiftSwapRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new RespondShiftSwapCommand(id, v, b.Accept), ct))
            .WithSummary("Đồng nghiệp đồng ý (trình trưởng khoa duyệt qua SYS) hoặc từ chối (If-Match)");
        swaps.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelShiftSwapCommand(id, v), ct))
            .WithSummary("Người đề nghị hủy khi đồng nghiệp chưa trả lời (If-Match)");
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{Prefix}/Workflow_Instance/{x.Id}");
}
