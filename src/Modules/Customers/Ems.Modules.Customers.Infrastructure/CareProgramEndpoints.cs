using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.BuildingBlocks.Web.Security;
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
                        b.OffsetDays, b.IntervalDays, b.ZaloTemplateId), ct)).ToCreated(http, x => $"{ModuleExtensions.ApiPrefix}/Care_Program/{x.Id}"))
                .WithSummary("Tạo chương trình (nháp)");
            programs.MapPatch("/{id:guid}", (Guid id, SaveCareProgramRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SaveCareProgramCommand(id, v, b.Code, b.Name, b.Trigger, b.SegmentRuleId, b.Channel, b.Subject,
                        b.MessageTemplate, b.OffsetDays, b.IntervalDays, b.ZaloTemplateId), ct))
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

            var surveys = api.MapResource("Survey_Invitation", "CRM");
            surveys.MapGet("/", async ([Microsoft.AspNetCore.Mvc.FromQuery(Name = "From")] DateOnly from, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "To")] DateOnly to,
                    ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListSurveyResponsesQuery(from, to), ct)).ToOk(http))
                .WithSummary("Khảo sát hài lòng gửi trong kỳ (1000 gần nhất): trạng thái, điểm, góp ý – quyền báo cáo CRM");
        }

        /// <summary>
        /// Trang khảo sát công khai (không đăng nhập): mã trong đường dẫn là bằng chứng; nhận diện lời mời rồi đặt phiên công ty của lời mời (người thao tác =
        /// mã lời mời) cho lệnh ghi. Mã sai → 404.
        /// </summary>
        public static void MapPublic(IEndpointRouteBuilder app)
        {
            var group = app.MapGroup($"{ModuleExtensions.ApiPrefix}/Public/Survey").AllowAnonymous().WithTags("CRM");
            group.MapGet("/{token}", async (string token, HttpContext http, SurveyResponder responder, CancellationToken ct) =>
                    await AuthorizeAsync(http, responder, token, ct) is { } id ? Results.Ok(await responder.GetAsync(id, ct)) : Results.NotFound())
                .Produces<SurveyPublicDto>()
                .WithSummary("Khảo sát hài lòng công khai: tên tổ chức, người được mời, câu hỏi, trạng thái (Open/Answered/Expired)");
            group.MapPost("/{token}", async (string token, AnswerSurveyRequest b, HttpContext http, SurveyResponder responder, CancellationToken ct) =>
                    await AuthorizeAsync(http, responder, token, ct) is { } id ? (await responder.AnswerAsync(id, b, ct)).ToOk(http) : Results.NotFound())
                .Produces<SurveyPublicDto>()
                .WithSummary("Trả lời khảo sát (điểm 1–5, góp ý) – một lần, trước hạn; CRM ghi tương tác Survey");
        }

        private static async Task<Guid?> AuthorizeAsync(HttpContext http, SurveyResponder responder, string token, CancellationToken ct)
        {
            var found = await responder.IdentifyAsync(token, ct);
            if (found is not { } invitation) return null;
            http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [
                new System.Security.Claims.Claim(EmsClaimTypes.Subject, invitation.Id.ToString()),
                new System.Security.Claims.Claim(EmsClaimTypes.CompanyId, invitation.CompanyId.ToString()),
                new System.Security.Claims.Claim(EmsClaimTypes.LoginName, "survey"),
            ], "Survey"));
            return invitation.Id;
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

    internal sealed partial class SurveyInvitationConfiguration
    {
        // Mã đường dẫn tra trên mọi công ty (trang công khai chưa biết công ty) → băm duy nhất toàn hệ thống.
        partial void ConfigureCustom(EntityTypeBuilder<SurveyInvitation> builder)
        {
            builder.HasIndex(x => x.TokenHash).IsUnique();
            builder.HasIndex(x => new { x.CompanyId, x.CreatedAt });
        }
    }
}
