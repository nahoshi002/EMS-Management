using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Organization.Application.Branches;
using Ems.Modules.Organization.Application.Companies;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Ems.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Endpoint mỏng: map DTO → lệnh, gửi qua ISender, đổi Result → HTTP. Quyền kiểm tra trong pipeline.</summary>
internal static class OrganizationEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        MapCompany(api);
        MapBranches(api);
        MapDepartments(api);
        MapPositions(api);
    }

    private static void MapCompany(IEndpointRouteBuilder api)
    {
        var group = api.MapResource("Company", "ORG");

        group.MapGet("/Current", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetCurrentCompanyQuery(), ct)).ToOkWithETag(http))
            .WithSummary("Công ty của phiên hiện tại");

        group.MapPatch("/Current", (UpdateCompanyRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateCurrentCompanyCommand(v, body.Code, body.Name, body.TimeZone), ct))
            .WithSummary("Cập nhật công ty (If-Match)");
    }

    private static void MapBranches(IEndpointRouteBuilder api)
    {
        var group = api.MapResource("Branch", "ORG");

        group.MapGet("/", async ([AsParameters] OrgListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListBranchesQuery(p.ToPageRequest(), p.Search, p.Status), ct)).ToOk(http))
            .WithSummary("Danh sách chi nhánh");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetBranchQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("Chi tiết chi nhánh");

        group.MapPost("/", async (SaveBranchRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateBranchCommand(body.Code, body.Name, body.Address), ct))
                .ToCreated(http, b => $"{ModuleExtensions.ApiPrefix}/Branch/{b.Id}"))
            .WithSummary("Tạo chi nhánh");

        group.MapPatch("/{id:guid}", (Guid id, SaveBranchRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateBranchCommand(id, v, body.Code, body.Name, body.Address), ct))
            .WithSummary("Cập nhật chi nhánh (If-Match)");

        group.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeBranchStatusCommand(id, v, OrganizationStatus.Inactive), ct))
            .WithSummary("Ngừng hoạt động chi nhánh (If-Match)");

        group.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeBranchStatusCommand(id, v, OrganizationStatus.Active), ct))
            .WithSummary("Kích hoạt lại chi nhánh (If-Match)");

        group.MapGet("/{id:guid}/Manager", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetBranchManagerQuery(id), ct)).ToOk(http))
            .Produces<BranchManagerInfo>()
            .WithSummary("Người phụ trách chi nhánh (nguồn người duyệt cấp chi nhánh)");

        group.MapPut("/{id:guid}/Manager", async (Guid id, SetBranchManagerRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SetBranchManagerCommand(id, body.EmployeeId), ct)).ToOk(http))
            .Produces<BranchManagerInfo>()
            .WithSummary("Gán / bỏ người phụ trách chi nhánh");
    }

    private static void MapDepartments(IEndpointRouteBuilder api)
    {
        var group = api.MapResource("Department", "ORG");

        group.MapGet("/", async ([AsParameters] DepartmentListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDepartmentsQuery(p.ToPageRequest(), p.Search, p.Status, p.BranchId,
                    p.ParentDepartmentId, p.EffectiveOn), ct)).ToOk(http))
            .WithSummary("API-ORG-01 · Danh sách phòng ban có lọc, phân trang");

        group.MapGet("/Tree", async ([FromQuery(Name = "Effective_On")] DateOnly? effectiveOn,
                    [FromQuery(Name = "Include_Inactive")] bool? includeInactive,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetDepartmentTreeQuery(effectiveOn, includeInactive ?? false), ct)).ToOk(http))
            .WithSummary("Cây phòng ban tại một ngày");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetDepartmentQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-ORG-03 · Chi tiết phòng ban");

        group.MapPost("/", async (SaveDepartmentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateDepartmentCommand(body.Code, body.Name, body.BranchId, body.ParentDepartmentId,
                    body.EffectiveFrom, body.EffectiveTo, body.ManagerEmployeeId), ct))
                .ToCreated(http, d => $"{ModuleExtensions.ApiPrefix}/Department/{d.Id}"))
            .WithSummary("API-ORG-02 · Tạo phòng ban");

        group.MapPatch("/{id:guid}", (Guid id, SaveDepartmentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateDepartmentCommand(id, v, body.Code, body.Name, body.BranchId,
                    body.ParentDepartmentId, body.EffectiveFrom, body.EffectiveTo, body.ManagerEmployeeId), ct))
            .WithSummary("API-ORG-04 · Cập nhật phòng ban (If-Match)");

        group.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeDepartmentStatusCommand(id, v, OrganizationStatus.Inactive), ct))
            .WithSummary("Ngừng sử dụng phòng ban (If-Match)");

        group.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeDepartmentStatusCommand(id, v, OrganizationStatus.Active), ct))
            .WithSummary("Kích hoạt lại phòng ban đã ngừng (If-Match) – phương án thành lập phải trình duyệt");

        group.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                return (await sender.Send(new SubmitDepartmentCommand(id), ct)).ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
            })
            .WithSummary("API-ORG-05 · Trình duyệt phương án thành lập (202); duyệt xong đơn vị chuyển Active");

        group.MapGet("/Report", async ([FromQuery(Name = "Effective_On")] DateOnly? on, [FromQuery(Name = "Department_ID")] Guid? departmentId,
                    [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                var export = file is not null; // csv/xlsx/pdf cùng ghi nhật ký xuất như CSV trước đây
                var result = await sender.Send(new GetOrganizationReportQuery(on, departmentId, export), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                if (file is not { } f) return Results.Ok(result.Value);
                if (f == Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv)
                    return Results.File(OrganizationReportCsv.Write(result.Value), "text/csv; charset=utf-8", $"bao-cao-to-chuc-{result.Value.On:yyyyMMdd}.csv");
                return ReportFiles.File(http, f, () => OrganizationReportCsv.Write(result.Value),
                    () => OrganizationReportDocument.Build(result.Value, departmentId), $"bao-cao-to-chuc-{result.Value.On:yyyyMMdd}");
            })
            .WithSummary("API-ORG-06 · Báo cáo tổ chức tại ngày: định biên/đang giữ, số người chính/kiêm nhiệm, thiếu người phụ trách (Format=json|csv|xlsx|pdf)");

        // C4 (chốt 2026-12-12, AC11): phương án thay đổi đơn vị đang có (đổi cấp trên, đổi tên, ngừng) – duyệt + ngày hiệu lực.
        var plans = api.MapResource("Organization_Change_Plan", "ORG");
        plans.MapGet("/", async ([FromQuery(Name = "Department_ID")] Guid? departmentId, [FromQuery(Name = "Status")] OrganizationChangePlanStatus? status,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListOrganizationChangePlansQuery(departmentId, status), ct)).ToOk(http))
            .WithSummary("C4 · Phương án thay đổi cơ cấu (lọc theo đơn vị, trạng thái) kèm cờ đang chờ duyệt");
        plans.MapPost("/", async (CreateOrganizationChangePlanRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateOrganizationChangePlanCommand(body.DepartmentId, body.Type, body.NewParentDepartmentId, body.NewName,
                    body.EffectiveDate, body.Reason), ct))
                .ToCreated(http, p => $"{ModuleExtensions.ApiPrefix}/Organization_Change_Plan/{p.Plan.Id}"))
            .WithSummary("C4 · Lập phương án đổi cấp trên / đổi tên / ngừng đơn vị (nháp)");
        plans.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SubmitOrganizationChangePlanCommand(id), ct))
                .ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}"))
            .WithSummary("C4 · Trình duyệt phương án (202); duyệt xong chờ ngày hiệu lực, Worker áp dụng");
        plans.MapPost("/{id:guid}/Cancel", (Guid id, OrganizationChangePlanCancelRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelOrganizationChangePlanCommand(id, v, body.Reason), ct))
            .WithSummary("C4 · Hủy phương án chưa áp dụng, có lý do (If-Match)");
    }

    private static void MapPositions(IEndpointRouteBuilder api)
    {
        var group = api.MapResource("Position", "ORG");

        group.MapGet("/", async ([AsParameters] PositionListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPositionsQuery(p.ToPageRequest(), p.Search, p.Status, p.DepartmentId), ct)).ToOk(http))
            .WithSummary("Danh sách vị trí");

        // Chốt 2026-11-28: lãnh đạo đơn vị theo chức danh (Trưởng / Phó) – nguồn người duyệt theo cấp.
        group.MapGet("/Leadership", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPositionLeadershipQuery(), ct)).ToOk(http))
            .Produces<IReadOnlyList<PositionLeadershipInfo>>()
            .WithSummary("Vai trò lãnh đạo (Head/Deputy) của các chức danh");

        group.MapPut("/{id:guid}/Leadership", async (Guid id, SetPositionLeadershipRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SetPositionLeadershipCommand(id, body.Role), ct)).ToOk(http))
            .Produces<PositionLeadershipInfo>()
            .WithSummary("Gán vai trò lãnh đạo cho chức danh: Head = trưởng, Deputy = phó, null = bỏ");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetPositionQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("Chi tiết vị trí");

        group.MapPost("/", async (SavePositionRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreatePositionCommand(body.DepartmentId, body.Code, body.Name, body.Headcount, body.Description), ct))
                .ToCreated(http, p => $"{ModuleExtensions.ApiPrefix}/Position/{p.Id}"))
            .WithSummary("Tạo vị trí");

        group.MapPatch("/{id:guid}", (Guid id, SavePositionRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdatePositionCommand(id, v, body.DepartmentId, body.Code, body.Name,
                    body.Headcount, body.Description), ct))
            .WithSummary("Cập nhật vị trí (If-Match)");

        group.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangePositionStatusCommand(id, v, OrganizationStatus.Inactive), ct))
            .WithSummary("Ngừng sử dụng vị trí (If-Match)");

        group.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangePositionStatusCommand(id, v, OrganizationStatus.Active), ct))
            .WithSummary("Kích hoạt lại vị trí (If-Match)");
    }
}

/// <summary>C4: lập phương án thay đổi đơn vị (Type = Reparent | Rename | Deactivate).</summary>
internal sealed record CreateOrganizationChangePlanRequest(Guid DepartmentId, OrganizationChangePlanType Type, Guid? NewParentDepartmentId, string? NewName,
    DateOnly EffectiveDate, string Reason);

internal sealed record OrganizationChangePlanCancelRequest(string Reason);

internal class OrgListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public OrganizationStatus? Status { get; set; }
}

internal sealed class DepartmentListParameters : OrgListParameters
{
    [FromQuery(Name = "Branch_ID")]
    public Guid? BranchId { get; set; }

    [FromQuery(Name = "Parent_Department_ID")]
    public Guid? ParentDepartmentId { get; set; }

    [FromQuery(Name = "Effective_On")]
    public DateOnly? EffectiveOn { get; set; }
}

internal sealed class PositionListParameters : OrgListParameters
{
    [FromQuery(Name = "Department_ID")]
    public Guid? DepartmentId { get; set; }
}
