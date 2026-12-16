using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.HumanResource.Infrastructure;

/// <summary>HR · Hồ sơ nhân sự và CER · Bằng cấp, chứng chỉ (cùng schema Human_Resource). GĐ 1: Employee, Employee_Assignment; GĐ 3: hợp đồng, quyết định, đánh giá, bàn giao, CER.</summary>
public sealed class HumanResourceModule : IModule
{
    public string Code => "HR";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<HumanResourceDbContext>(configuration, HumanResourceDbContext.SchemaName);
        services.AddDataCorrection<HumanResourceDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<IHumanResourceDbContext>(sp => sp.GetRequiredService<HumanResourceDbContext>());
        services.AddSingleton<Application.Personnel.IIdentityImageTools, Identity.OpenCvIdentityImageTools>(); // xác thực CCCD (2026-12-06)
        services.AddHumanResourceApplication();
        services.AddOptions<Application.Personnel.PersonnelOptions>().Bind(configuration.GetSection(Application.Personnel.PersonnelOptions.SectionName));
        services.AddOptions<Application.Credentials.CredentialReminderOptions>()
            .Bind(configuration.GetSection(Application.Credentials.CredentialReminderOptions.SectionName));
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, PersonnelLifecycleJob>();
        services.AddOptions<Application.Personnel.ProbationReminderOptions>()
            .Bind(configuration.GetSection(Application.Personnel.ProbationReminderOptions.SectionName));
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, CredentialReminderJob>();
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, ProbationReminderJob>();
        // C2/C3 (chốt 2026-12-12): báo người phụ trách việc tiếp nhận; đóng hồ sơ nghỉ việc → khóa tài khoản.
        services.AddScoped<BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, EmployeeHiringTaskAssignedHandler>();
        services.AddScoped<BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, OffboardingClosedHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        PersonnelEndpoints.Map(api);

        var group = api.MapResource("Employee", "HR");

        group.MapGet("/", async ([AsParameters] EmployeeListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEmployeesQuery(p.ToPageRequest(), p.Search, p.Status, p.DepartmentId, p.EffectiveOn, p.ContractExpiringDays), ct)).ToOk(http))
            .WithSummary("API-HR-01 · Danh sách nhân viên trong phạm vi quyền");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEmployeeQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-HR-03 · Chi tiết nhân viên");

        group.MapPost("/", async (SaveEmployeeRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateEmployeeCommand(body.Code, body.Name, body.BirthDate, body.Email, body.Phone,
                    body.IdentityNumber, body.HireDate), ct))
                .ToCreated(http, e => $"{ModuleExtensions.ApiPrefix}/Employee/{e.Id}"))
            .WithSummary("API-HR-02 · Tạo hồ sơ nhân viên");

        group.MapPatch("/{id:guid}", (Guid id, SaveEmployeeRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateEmployeeCommand(id, v, body.Code, body.Name, body.BirthDate, body.Email,
                    body.Phone, body.IdentityNumber, body.HireDate), ct))
            .WithSummary("API-HR-04 · Cập nhật hồ sơ (If-Match)");

        group.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeEmployeeStatusCommand(id, v, EmployeeStatus.Inactive), ct))
            .WithSummary("Ngừng hoạt động hồ sơ (If-Match) – không xóa");

        group.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ChangeEmployeeStatusCommand(id, v, EmployeeStatus.Active), ct))
            .WithSummary("Kích hoạt lại hồ sơ đã ngừng (If-Match) – hồ sơ nháp phải trình duyệt");

        group.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                return (await sender.Send(new SubmitEmployeeCommand(id), ct)).ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
            })
            .WithSummary("API-HR-05 · Trình phát hành hồ sơ (202); duyệt xong hồ sơ chuyển Active");

        group.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to,
                    [FromQuery(Name = "Effective_On")] DateOnly? on, [FromQuery(Name = "Department_ID")] Guid? departmentId,
                    [FromQuery(Name = "Format")] string? format, [FromQuery(Name = "Section")] string? section,
                    ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                var export = file is not null; // csv/xlsx/pdf cùng ghi nhật ký xuất như CSV trước đây
                var result = await sender.Send(new Application.Reports.GetHumanResourceReportQuery(from, to, on, departmentId, export), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                if (file is not { } f) return Results.Ok(result.Value);
                var incomplete = string.Equals(section, "Incomplete", StringComparison.OrdinalIgnoreCase);
                if (f == Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv)
                    return Results.File(Application.Reports.HumanResourceReportCsv.Write(result.Value, incomplete), "text/csv; charset=utf-8",
                        $"bao-cao-nhan-su-{(incomplete ? "ho-so-thieu" : "phong-ban")}-{result.Value.On:yyyyMMdd}.csv");
                return ReportFiles.File(http, f, () => [], () => Application.Reports.HumanResourceReportDocument.Build(result.Value, departmentId),
                    $"bao-cao-nhan-su-{result.Value.On:yyyyMMdd}");
            })
            .Produces<HumanResourceReportDto>()
            .WithSummary("API-HR-06 · Báo cáo nhân sự: cơ cấu theo phòng ban, biến động trong kỳ, hồ sơ thiếu (Format=json|csv|xlsx|pdf; csv: Section=Departments|Incomplete)");

        group.MapGet("/{id:guid}/Assignments", async (Guid id, [FromQuery(Name = "Effective_On")] DateOnly? on,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListAssignmentsQuery(id, on), ct)).ToOk(http))
            .WithSummary("FR-HR-004 · Phân công công tác (lọc theo ngày)");

        group.MapPost("/{id:guid}/Assignments", async (Guid id, CreateAssignmentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateAssignmentCommand(id, body.PositionId, body.DepartmentId, body.IsPrimary,
                    body.EffectiveFrom, body.EffectiveTo), ct))
                .ToCreated(http, a => $"{ModuleExtensions.ApiPrefix}/Employee/{id}/Assignments/{a.Id}"))
            .WithSummary("Phân công vị trí (BR-HR-01: một phân công chính)");

        group.MapPost("/{id:guid}/Assignments/{assignmentId:guid}/End", (Guid id, Guid assignmentId, EndAssignmentRequest body,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new EndAssignmentCommand(id, assignmentId, v, body.EffectiveTo), ct))
            .WithSummary("Kết thúc phân công (If-Match)");
    }
}

internal sealed class EmployeeListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public EmployeeStatus? Status { get; set; }

    [FromQuery(Name = "Department_ID")]
    public Guid? DepartmentId { get; set; }

    [FromQuery(Name = "Effective_On")]
    public DateOnly? EffectiveOn { get; set; }

    /// <summary>Có hợp đồng đang hiệu lực hết hạn trong N ngày tới (thẻ trang chủ).</summary>
    [FromQuery(Name = "Contract_Expiring_Days")]
    public int? ContractExpiringDays { get; set; }
}
