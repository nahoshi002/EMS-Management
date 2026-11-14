using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Customers.Infrastructure
{
    /// <summary>Chăm sóc khách hàng (chốt 2026-11-14): nhóm động, chương trình chăm sóc tự động.</summary>
    internal static class CareProgramEndpoints
    {
        public static void Map(IEndpointRouteBuilder api)
        {
            var segments = api.MapResource("Customer_Segment_Rule", "CRM");
            segments.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListSegmentRulesQuery(), ct)).ToOk(http))
                .WithSummary("Nhóm khách hàng động");
            segments.MapPost("/", async (SaveSegmentRuleRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new SaveSegmentRuleCommand(null, null, b.Code, b.Name, b.Segment, b.NoInteractionDays, b.BirthdayThisMonth, b.HasOpenCareTask, true), ct))
                    .ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Customer_Segment_Rule/{x.Rule.Id}"))
                .WithSummary("Tạo nhóm động (điều kiện AND)");
            segments.MapPatch("/{id:guid}", (Guid id, SaveSegmentRuleRequest b, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "Active")] bool? active, ISender sender,
                    HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SaveSegmentRuleCommand(id, v, b.Code, b.Name, b.Segment, b.NoInteractionDays, b.BirthdayThisMonth,
                        b.HasOpenCareTask, active ?? true), ct))
                .WithSummary("Sửa nhóm (If-Match); Active=false để ngừng");
            segments.MapGet("/{id:guid}/Members", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new PreviewSegmentQuery(id), ct)).ToOk(http))
                .WithSummary("Xem trước thành viên (khách hàng, người liên hệ) hiện thỏa điều kiện");

            var programs = api.MapResource("Care_Program", "CRM");
            programs.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListCareProgramsQuery(), ct)).ToOk(http))
                .WithSummary("Chương trình chăm sóc tự động");
            programs.MapPost("/", async (SaveCareProgramRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new SaveCareProgramCommand(null, null, b.Code, b.Name, b.Trigger, b.SegmentRuleId, b.Channel, b.Subject, b.MessageTemplate,
                        b.OffsetDays, b.IntervalDays), ct)).ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Care_Program/{x.Id}"))
                .WithSummary("Tạo chương trình (nháp)");
            programs.MapPatch("/{id:guid}", (Guid id, SaveCareProgramRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SaveCareProgramCommand(id, v, b.Code, b.Name, b.Trigger, b.SegmentRuleId, b.Channel, b.Subject,
                        b.MessageTemplate, b.OffsetDays, b.IntervalDays), ct))
                .WithSummary("Sửa chương trình (If-Match) – về nháp, phải duyệt lại");
            programs.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new SubmitCareProgramCommand(id), ct)).ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}"))
                .WithSummary("Trình duyệt nội dung qua SYS (202) – duyệt xong chương trình chạy");
            programs.MapPost("/{id:guid}/Pause", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetCareProgramRunningCommand(id, v, false), ct))
                .WithSummary("Tạm dừng (If-Match)");
            programs.MapPost("/{id:guid}/Resume", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetCareProgramRunningCommand(id, v, true), ct))
                .WithSummary("Chạy lại (If-Match)");
            programs.MapGet("/{id:guid}/Run", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListCareProgramRunsQuery(id), ct)).ToOk(http))
                .WithSummary("Các lần chạy (500 gần nhất): lịch, kết quả từng người liên hệ");
        }
    }

    /// <summary>Worker: chạy chương trình chăm sóc (từng công ty một scope).</summary>
    internal sealed class CareProgramJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, IOptions<CareProgramOptions> options,
        ILogger<CareProgramJob> logger) : IScheduledJob
    {
        public string Name => "CRM.CareProgram";

        public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes));

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            if (!options.Value.Enabled) return;
            foreach (var companyId in await organization.GetActiveCompanyIdsAsync(cancellationToken))
            {
                using var scope = scopes.CreateScope();
                scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, null);
                var done = await scope.ServiceProvider.GetRequiredService<CareProgramEngine>().RunAsync(cancellationToken);
                if (done > 0) logger.LogInformation("Chương trình chăm sóc: đã xử lý {Count} lần chạy cho công ty {CompanyId}.", done, companyId);
            }
        }
    }
}

namespace Ems.Modules.Customers.Infrastructure.Persistence
{
    internal sealed partial class CustomerSegmentRuleConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<CustomerSegmentRule> builder) => builder.HasCompanyUniqueIndex(nameof(CustomerSegmentRule.Code));
    }

    internal sealed partial class CareProgramConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<CareProgram> builder) => builder.HasCompanyUniqueIndex(nameof(CareProgram.Code));
    }

    internal sealed partial class CareProgramRunConfiguration
    {
        // Một lần chạy mỗi (chương trình, người liên hệ, khóa) – không gửi trùng khi Worker chạy lại.
        partial void ConfigureCustom(EntityTypeBuilder<CareProgramRun> builder)
        {
            builder.HasIndex(x => new { x.CompanyId, x.CareProgramId, x.ContactId, x.Key }).IsUnique();
            builder.HasIndex(x => new { x.CompanyId, x.Outcome, x.DueOn });
        }
    }
}
