using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Security;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Outbox;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Application.Notifications;
using Ems.Modules.Communication.Application.Reports;
using Ems.Modules.Communication.Application.Sending;
using Ems.Modules.Communication.Application.Templates;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Communication.Infrastructure.Persistence;
using Ems.Modules.Communication.Infrastructure.Sending;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Communication.Infrastructure;

/// <summary>EML · Email và thông báo (schema Communication). Endpoint theo danh mục API-EML (sổ 06) + thông báo nội bộ.</summary>
public sealed class CommunicationModule : IModule
{
    private const string Prefix = ModuleExtensions.ApiPrefix;

    public string Code => "EML";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<CommunicationDbContext>(configuration, CommunicationDbContext.SchemaName);
        services.AddDataCorrection<CommunicationDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<ICommunicationDbContext>(sp => sp.GetRequiredService<CommunicationDbContext>());
        services.AddCommunicationApplication();
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName));
        services.AddOptions<SmtpOptions>().Bind(configuration.GetSection(SmtpOptions.SectionName));
        // Kênh SMS / Zalo OA (chốt 2026-11-14).
        services.AddOptions<Application.Channels.ChannelOptions>().Bind(configuration.GetSection(Application.Channels.ChannelOptions.SectionName));
        services.AddHttpClient("channels", c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<Application.Channels.IChannelProvider>(_ => new Sending.FileChannelProvider(Domain.ChannelMessageChannel.Sms));
        services.AddScoped<Application.Channels.IChannelProvider>(_ => new Sending.FileChannelProvider(Domain.ChannelMessageChannel.Zalo));
        services.AddScoped<Application.Channels.IChannelProvider, Sending.HttpSmsProvider>();
        services.AddScoped<Application.Channels.IChannelProvider, Sending.ZaloOaProvider>();
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, Sending.ChannelDispatchJob>();
        // Zalo OA: token lưu CSDL (mã hóa), tự làm mới qua OAuth v4 (chốt 2026-11-23 theo tài liệu Zalo).
        services.AddSingleton<Application.Channels.IZaloTokenProtector, Sending.ZaloTokenProtector>();
        services.AddScoped<Application.Channels.IZaloOAuthClient, Sending.ZaloOAuthClient>();
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, Sending.ZaloTokenRefreshJob>();
        // Zalo: mẫu ZBS (gửi qua số điện thoại – tính phí), webhook người quan tâm OA (2026-11-23).
        services.AddScoped<Application.Channels.IZaloOpenApi, Sending.ZaloOpenApiClient>();
        services.AddScoped<Application.Channels.IChannelProvider, Sending.ZaloTemplateProvider>();
        services.AddScoped<Application.Channels.IChannelProvider>(_ => new Sending.FileChannelProvider(Domain.ChannelMessageChannel.Zalo_Template));
        services.AddScoped<IOutboxMessageHandler, Sending.ZaloUserInfoSharedHandler>();
        // Thông báo đẩy lên app di động (KT-05 / GĐ 7, chốt 2026-11-14): Expo Push.
        services.AddOptions<Application.Push.PushOptions>().Bind(configuration.GetSection(Application.Push.PushOptions.SectionName));
        services.AddHttpClient("push", c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<Application.Push.IPushProvider, Sending.FilePushProvider>();
        services.AddScoped<Application.Push.IPushProvider, Sending.ExpoPushProvider>();
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, Sending.PushDispatchJob>();
        // Dọn thông báo đã đọc quá hạn giữ (chốt 2026-11-23).
        services.AddOptions<Application.Notifications.NotificationOptions>().Bind(configuration.GetSection(Application.Notifications.NotificationOptions.SectionName));
        services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, NotificationRetentionJob>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IOutboxMessageHandler, EmailMessageQueuedHandler>();
        services.AddScoped<IOutboxMessageHandler, EmailContactMessageAcceptedHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var deliveryTest = api.MapResource("Delivery_Test", "EML");
        deliveryTest.MapPost("/", async (DeliveryTestRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Channels.SendDeliveryTestCommand(body.Channel ?? "", body.Address ?? "", body.ZaloTemplateId), ct)).ToOk(http))
            .RequirePermissionOf<Application.Channels.SendDeliveryTestCommand>()
            .Produces<Application.Channels.DeliveryTestResult>()
            .WithSummary("Gửi thử cấu hình Email/SMS/Zalo tới một địa chỉ (nội dung cố định, xếp hàng cho Worker gửi)");

        var channels = api.MapResource("Channel_Message", "EML");
        channels.MapGet("/", async ([Microsoft.AspNetCore.Mvc.FromQuery(Name = "Channel")] ChannelMessageChannel? channel,
                [Microsoft.AspNetCore.Mvc.FromQuery(Name = "Status")] ChannelMessageStatus? status, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Channels.ListChannelMessagesQuery(channel, status), ct)).ToOk(http))
            .WithSummary("Tin SMS / Zalo OA (500 tin mới nhất) – theo dõi gửi, lỗi");
        channels.MapPost("/{id:guid}/Retry", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new Application.Channels.RetryChannelMessageCommand(id, v), ct))
            .WithSummary("Gửi lại tin đã thất bại (If-Match)");

        var zalo = api.MapResource("Zalo_OA_Connection", "EML");
        zalo.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Channels.GetZaloOaStatusQuery(), ct)).ToOk(http))
            .Produces<Application.Channels.ZaloOaStatusDto>()
            .WithSummary("Trạng thái kết nối Zalo OA (không trả token)");
        zalo.MapPost("/Connect", async (ConnectZaloOaRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Channels.ConnectZaloOaCommand(body.RefreshToken, body.OaId), ct)).ToOk(http))
            .RequirePermissionOf<Application.Channels.ConnectZaloOaCommand>()
            .Produces<Application.Channels.ZaloOaStatusDto>()
            .WithSummary("Kết nối (lại) Zalo OA bằng refresh token (Zalo API Explorer) – EMS làm mới ngay để kiểm tra");
        zalo.MapPost("/Disconnect", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Channels.DisconnectZaloOaCommand(), ct)).ToOk(http))
            .Produces<Application.Channels.ZaloOaStatusDto>()
            .WithSummary("Ngắt kết nối Zalo OA: xóa token đã lưu");

        var templates = api.MapResource("Zalo_Template", "EML");
        templates.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Channels.ListZaloTemplatesQuery(), ct)).ToOk(http))
            .Produces<IReadOnlyList<Application.Channels.ZaloTemplateViewDto>>()
            .WithSummary("Mẫu tin ZBS đã đồng bộ: tham số, đơn giá, cách điền, mẫu dự phòng");
        templates.MapPost("/Sync", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Channels.SyncZaloTemplatesCommand(), ct)).ToOk(http))
            .Produces<IReadOnlyList<Application.Channels.ZaloTemplateViewDto>>()
            .WithSummary("Đồng bộ mẫu ZBS từ Zalo (giữ cách điền đã đặt; mẫu không còn → Removed)");
        templates.MapPut("/{id:guid}/Mapping", (Guid id, ConfigureZaloTemplateRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new Application.Channels.ConfigureZaloTemplateCommand(id, v, body.Mapping ?? new Dictionary<string, string>(),
                    body.IsFallback), ct))
            .RequirePermissionOf<Application.Channels.ConfigureZaloTemplateCommand>()
            .Produces<Application.Channels.ZaloTemplateViewDto>()
            .WithSummary("Đặt cách điền tham số (biến {{Contact_Name}}, {{Customer_Name}}, {{Message}}, {{Today}}) và mẫu dự phòng (If-Match)");

        MapTemplates(api);
        MapCampaigns(api);
        MapMessages(api);
        MapNotifications(api);
    }

    /// <summary>Webhook Zalo OA (không token – kiểm chữ ký X-ZEvent-Signature): người quan tâm, tin nhắn, chia sẻ thông tin.</summary>
    public void MapPublicEndpoints(IEndpointRouteBuilder app) =>
        app.MapPost($"{Prefix}/Public/Zalo/Webhook", ZaloWebhookEndpoint.HandleAsync).AllowAnonymous().WithTags("EML")
            .WithSummary("Webhook Zalo OA: follow/unfollow, user_send_*, user_submit_info (chữ ký sai → 401; sự kiện không xử lý → 200)");

    private static void MapTemplates(IEndpointRouteBuilder api)
    {
        var templates = api.MapResource("Email_Template", "EML");

        templates.MapGet("/", async ([AsParameters] TemplateListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEmailTemplatesQuery(p.ToPageRequest(), p.Search, p.ModuleCode, p.Status), ct)).ToOk(http))
            .WithSummary("Danh mục mẫu email");

        templates.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEmailTemplateQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("Mẫu kèm các phiên bản");

        templates.MapPost("/", async (CreateEmailTemplateRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateEmailTemplateCommand(body.Code, body.Name, body.ModuleCode), ct))
                .ToCreated(http, t => $"{Prefix}/Email_Template/{t.Id}"))
            .WithSummary("API-EML-11 · Tạo mã mẫu email (mã duy nhất – 409 khi trùng)");

        templates.MapPost("/{id:guid}/Status", async (Guid id, ChangeStatusBody body, ISender sender, HttpContext http, CancellationToken ct) =>
                EmlHttp.TryEnum<EmailTemplateStatus>(body.Status, "status", out var status, out var error)
                    ? await sender.SendVersionedAsync(http, v => new ChangeEmailTemplateStatusCommand(id, v, status), ct)
                    : ProblemFactory.ToProblem(http, error))
            .RequirePermissionOf<ChangeEmailTemplateStatusCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("Ngừng/dùng lại mẫu (If-Match)");

        var versions = api.MapResource("Email_Template_Version", "EML");

        versions.MapPost("/", async (CreateEmailTemplateVersionRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateEmailTemplateVersionCommand(body.EmailTemplateId, body.Subject, body.Body, body.AllowedVariables ?? []), ct))
                .ToCreated(http, v => $"{Prefix}/Email_Template/{v.EmailTemplateId}"))
            .WithSummary("API-EML-12 · Tạo phiên bản mẫu nháp (biến trong nội dung phải thuộc AllowedVariables)");

        versions.MapPatch("/{id:guid}", (Guid id, CreateEmailTemplateVersionRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateEmailTemplateVersionCommand(id, v, body.Subject, body.Body, body.AllowedVariables ?? []), ct))
            .WithSummary("Sửa phiên bản nháp (If-Match) – bản đã phát hành không sửa");

        versions.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ActivateEmailTemplateVersionCommand(id, v), ct))
            .WithSummary("Phát hành phiên bản (bản đang dùng chuyển Retired) (If-Match)");
    }

    private static void MapCampaigns(IEndpointRouteBuilder api)
    {
        var campaigns = api.MapResource("Email_Campaign", "EML");

        campaigns.MapGet("/", async ([AsParameters] CampaignListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEmailCampaignsQuery(p.ToPageRequest(), p.Search, p.Status), ct)).ToOk(http))
            .WithSummary("API-EML-01 · Danh sách đợt gửi trong phạm vi quyền");

        campaigns.MapPost("/", async (CreateEmailCampaignRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateEmailCampaignCommand(body.EmailTemplateVersionId, body.Subject, body.Body), ct))
                .ToCreated(http, c => $"{Prefix}/Email_Campaign/{c.Id}"))
            .WithSummary("API-EML-02 · Tạo bản nháp: tự soạn hoặc từ phiên bản mẫu (bản sao – sửa không đổi mẫu gốc)");

        campaigns.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEmailCampaignQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-EML-03 · Chi tiết, số người nhận và số thư theo trạng thái");

        campaigns.MapPatch("/{id:guid}", (Guid id, UpdateEmailCampaignRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateEmailCampaignCommand(id, v, body.Subject, body.Body), ct))
            .WithSummary("API-EML-04 · Sửa nội dung (If-Match); đã chốt/duyệt thì về nháp, phải duyệt lại");

        campaigns.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new SubmitEmailCampaignCommand(id), ct);
                return result.IsSuccess
                    ? (IResult)TypedResults.Accepted($"{Prefix}/Workflow_Instance/{result.Value.Id}", result.Value)
                    : ProblemFactory.ToResult(http, result.Error);
            })
            .WithSummary("API-EML-05 · Trình duyệt ảnh chụp đã chốt qua SYS (202)");

        campaigns.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to,
                    [FromQuery(Name = "Format")] string? format, [FromQuery(Name = "Section")] string? section,
                    ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                var csv = file == Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv;
                // Mọi tệp tải về (csv/xlsx/pdf) ghi nhật ký xuất như CSV trước đây.
                var result = await sender.Send(new GetEmailReportQuery(from, to, file is not null), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                if (csv)
                    return Results.File(EmailReportCsv.Write(result.Value, section), "text/csv; charset=utf-8",
                        $"bao-cao-email-{(section ?? "Messages").ToLowerInvariant()}-{result.Value.From:yyyyMMdd}.csv");
                if (file is null) return Results.Ok(result.Value);
                var document = EmailReportDocument.Build(result.Value);
                return ReportFiles.File(http, file.Value, () => EmailReportCsv.Write(result.Value, section), () => document,
                    $"bao-cao-email-{result.Value.From:yyyyMMdd}");
            })
            .WithSummary("API-EML-06 · Báo cáo đợt gửi, thư theo trạng thái, thư chờ đối soát (Format=json|csv|xlsx|pdf, Section=Messages|Campaigns|Unknown cho csv)");

        campaigns.MapPost("/{id:guid}/Preview", async (Guid id, PreviewRequest? body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new PreviewEmailCampaignCommand(id, body?.RecipientId), ct)).ToOk(http))
            .WithSummary("API-EML-07 · Xem trước theo từng người nhận (biến thiếu, tệp)");

        campaigns.MapPost("/{id:guid}/Approve", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new FreezeEmailCampaignCommand(id, v), ct))
            .WithSummary("API-EML-08 · Chốt ảnh chụp nội dung, người nhận, tệp (If-Match); thiếu biến/tệp ngoài quyền → 422");

        campaigns.MapPost("/{id:guid}/Schedule", (Guid id, ScheduleCampaignRequest? body, ISender sender, HttpContext http, CancellationToken ct) =>
                SendAcceptedAsync(sender, http, v => new ScheduleEmailCampaignCommand(id, v, body?.ScheduledAt), ct))
            .WithSummary("API-EML-09 · Xếp hàng ngay hoặc theo lịch (202, If-Match) – chỉ khi còn khớp bản đã duyệt");

        campaigns.MapPost("/{id:guid}/Cancel", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var version = ETag.ReadIfMatch(http.Request);
                if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
                return (await sender.Send(new CancelEmailCampaignCommand(id, version.Value), ct)).ToOk(http);
            })
            .WithSummary("API-EML-10 · Hủy phần chưa bắt đầu gửi (200/409, If-Match)");

        campaigns.MapPost("/{id:guid}/Test_Send", async (Guid id, TestSendRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new TestSendEmailCampaignCommand(id, body.RecipientId, body.Address), ct))
                .ToCreated(http, m => $"{Prefix}/Email_Campaign/{id}/Messages"))
            .WithSummary("FR-EML-006 · Gửi thử nội dung của một người nhận tới địa chỉ thử (đánh dấu [GỬI THỬ])");

        campaigns.MapGet("/{id:guid}/Recipients", async (Guid id, [FromQuery(Name = "Status")] EmailRecipientStatus? status, ISender sender,
                    HttpContext http, CancellationToken ct) => (await sender.Send(new ListEmailRecipientsQuery(id, status), ct)).ToOk(http))
            .WithSummary("FR-EML-004 · Người nhận đã chốt (gồm địa chỉ lỗi, trùng)");

        campaigns.MapPost("/{id:guid}/Recipients", async (Guid id, AddRecipientsRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AddEmailRecipientsCommand(id, body.EmployeeIds, body.DepartmentId, body.Addresses, body.Values, body.ContactIds,
                    body.CustomerIds, body.CustomerSegment), ct)).ToOk(http))
            .WithSummary("FR-EML-004 · Thêm nhân viên, đơn vị (chốt thành danh sách), địa chỉ ngoài");

        campaigns.MapPost("/{id:guid}/Recipients/{recipientId:guid}/Remove", async (Guid id, Guid recipientId, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new RemoveEmailRecipientCommand(id, recipientId), ct)).ToOk(http))
            .WithSummary("Loại người nhận (Removed – không xóa)");

        campaigns.MapPost("/{id:guid}/Recipients/{recipientId:guid}/Values", async (Guid id, Guid recipientId, SetRecipientValuesRequest body,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SetEmailRecipientValuesCommand(id, recipientId, body.Values), ct)).ToOk(http))
            .WithSummary("FR-EML-003 · Giá trị biến riêng một người nhận");

        campaigns.MapPost("/{id:guid}/Attachments", async (Guid id, AddAttachmentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AddEmailAttachmentCommand(id, body.DocumentVersionId, body.RecipientId), ct)).ToOk(http))
            .WithSummary("FR-EML-005 · Đính kèm phiên bản tệp DOC (chung hoặc riêng một người)");

        campaigns.MapGet("/{id:guid}/Messages", async (Guid id, [AsParameters] MessageListParameters p, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new ListEmailMessagesQuery(id, p.ToPageRequest(), p.Status), ct)).ToOk(http))
            .WithSummary("FR-EML-010 · Thư thực tế từng người và trạng thái");
    }

    private static void MapMessages(IEndpointRouteBuilder api)
    {
        var messages = api.MapResource("Email_Message", "EML");

        // Hàng chờ email (2026-11-28): mọi thư trong phạm vi được xem – lọc trạng thái, người nhận/tiêu đề, thời gian tạo.
        messages.MapGet("/", async ([AsParameters] EmailQueueParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Sending.ListEmailQueueQuery(p.ToPageRequest(), p.Status, p.Search, p.From, p.To), ct)).ToOk(http))
            .Produces<Ems.BuildingBlocks.Application.Paging.PagedResult<Application.Sending.EmailQueueItemDto>>()
            .WithSummary("Hàng chờ email: mọi thư (đợt gửi, thư hệ thống, gửi thử) – trạng thái, số lần thử, lỗi gần nhất");
        messages.MapGet("/Summary", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Sending.GetEmailQueueSummaryQuery(), ct)).ToOk(http))
            .Produces<IReadOnlyList<Application.Sending.EmailQueueCountDto>>()
            .WithSummary("Hàng chờ email: số thư theo trạng thái");

        messages.MapGet("/{id:guid}/Attempts", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEmailAttemptsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-EML-011 · Các lần gửi và kết quả");

        messages.MapPost("/{id:guid}/Reconcile", async (Guid id, ReconcileMessageRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                EmlHttp.TryEnum<EmailMessageStatus>(body.Outcome, "outcome", out var outcome, out var error)
                    ? await sender.SendVersionedAsync(http, v => new ReconcileEmailMessageCommand(id, v, outcome, body.Reason), ct)
                    : ProblemFactory.ToProblem(http, error))
            .RequirePermissionOf<ReconcileEmailMessageCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("SQ08 · Đối soát thư Unknown (Queued = gửi lại, Accepted_By_Provider, Delivered, Bounced, Failed) có lý do (If-Match)");
    }

    private static void MapNotifications(IEndpointRouteBuilder api)
    {
        var notifications = api.MapResource("Notification", "EML");

        notifications.MapGet("/", async ([AsParameters] NotificationListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMyNotificationsQuery(p.ToPageRequest(), p.UnreadOnly ?? false, p.Search, p.Category), ct)).ToOk(http))
            .WithSummary("FR-EML-012 · Thông báo của tôi");

        notifications.MapPost("/{id:guid}/Read", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new MarkNotificationReadCommand(id), ct)).ToOk(http))
            .WithSummary("Đánh dấu đã đọc trong EMS");

        notifications.MapPost("/Read_All", async ([FromQuery(Name = "Category")] string? category, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new MarkAllNotificationsReadCommand(category), ct)).ToOk(http))
            .WithSummary("Đánh dấu đã đọc mọi thông báo chưa đọc của tôi (có thể theo nhóm) – trả số thông báo vừa đánh dấu");

        notifications.MapGet("/Summary", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetMyNotificationSummaryQuery(), ct)).ToOk(http))
            .Produces<NotificationSummaryDto>()
            .WithSummary("Số thông báo chưa đọc của tôi: tổng và theo nhóm");

        notifications.MapGet("/{id:guid}/Open", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new OpenNotificationQuery(id), ct)).ToOk(http))
            .WithSummary("FR-EML-012 · Mở hồ sơ nguồn – CanOpen theo quyền hiện tại");

        // App di động (KT-05 / GĐ 7): đăng ký điện thoại nhận thông báo đẩy của tài khoản đang đăng nhập.
        var devices = api.MapResource("Mobile_Device", "EML");
        devices.MapPost("/Register", async (RegisterMobileDeviceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Push.RegisterMobileDeviceCommand(b.PushToken, b.Platform, b.DeviceName), ct)).ToOk(http))
            .WithSummary("App đăng ký Expo push token cho tài khoản hiện tại (gọi mỗi lần mở app/đăng nhập)");
        devices.MapPost("/Unregister", async (UnregisterMobileDeviceRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new Application.Push.UnregisterMobileDeviceCommand(b.PushToken), ct)).ToOk(http))
            .WithSummary("Đăng xuất: ngừng đẩy thông báo tới máy");
    }

    private static async Task<IResult> SendAcceptedAsync<T>(ISender sender, HttpContext http, Func<byte[], IRequest<Result<T>>> build, CancellationToken ct)
        where T : Ems.SharedKernel.Contracts.IVersionedDto
    {
        var version = ETag.ReadIfMatch(http.Request);
        if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
        var result = await sender.Send(build(version.Value), ct);
        if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
        http.Response.Headers.ETag = ETag.Format(result.Value.RowVersion);
        return TypedResults.Accepted((string?)null, result.Value);
    }
}

public sealed record ChangeStatusBody(string Status);

public sealed record ConnectZaloOaRequest(string RefreshToken, string? OaId);

public sealed record ConfigureZaloTemplateRequest(IReadOnlyDictionary<string, string>? Mapping, bool IsFallback);

internal static class EmlHttp
{
    public static bool TryEnum<T>(string? value, string field, out T result, out Error error) where T : struct, Enum
    {
        if (Enum.TryParse(value?.Trim(), ignoreCase: true, out result) && Enum.IsDefined(result))
        {
            error = Error.None;
            return true;
        }
        error = Error.Validation(field, Texts.F("Giá trị phải là một trong: {0}.", string.Join(", ", Enum.GetNames<T>())));
        return false;
    }
}

internal sealed class TemplateListParameters : PageQueryParameters
{
    [FromQuery(Name = "Module_Code")]
    public string? ModuleCode { get; set; }

    [FromQuery(Name = "Status")]
    public EmailTemplateStatus? Status { get; set; }
}

internal sealed class CampaignListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public EmailCampaignStatus? Status { get; set; }
}

internal sealed class MessageListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public EmailMessageStatus? Status { get; set; }
}

internal sealed class EmailQueueParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public EmailMessageStatus? Status { get; set; }

    [FromQuery(Name = "From")]
    public DateTimeOffset? From { get; set; }

    [FromQuery(Name = "To")]
    public DateTimeOffset? To { get; set; }
}

internal sealed class NotificationListParameters : PageQueryParameters
{
    [FromQuery(Name = "Unread_Only")]
    public bool? UnreadOnly { get; set; }

    /// <summary>Nhóm thông báo: Case, Document, Personnel, Schedule, Equipment, Other.</summary>
    [FromQuery(Name = "Category")]
    public string? Category { get; set; }
}
