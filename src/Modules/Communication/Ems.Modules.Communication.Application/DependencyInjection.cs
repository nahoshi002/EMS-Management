using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Application.Notifications;
using Ems.Modules.Communication.Application.Sending;
using Ems.Modules.Communication.Application.Templates;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Communication.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddCommunicationApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, CommunicationDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<CampaignAccess>();
        services.AddScoped<CampaignRenderer>();
        services.AddScoped<EmailDispatcher>();
        services.AddScoped<INotificationPublisher, NotificationPublisher>();
        services.AddScoped<NotificationRetention>();
        services.AddOptions<NotificationOptions>();
        services.AddScoped<IEmailDraftFactory, EmailDraftFactory>();
        services.AddScoped<ISystemEmailSender, SystemEmailSender>();
        services.AddScoped<IChannelMessageSender, Channels.ChannelMessageSender>();
        services.AddScoped<Channels.ChannelDispatcher>();
        services.AddScoped<Channels.ZaloTokenProvider>();
        services.AddScoped<IZaloOaDirectory, Channels.ZaloOaDirectory>();
        services.AddScoped<Channels.ZaloWebhookProcessor>();
        services.AddScoped<Push.PushDispatcher>();
        services.AddOptions<Push.PushOptions>();
        services.AddOptions<Channels.ChannelOptions>();
        services.AddScoped<IWorkflowResourceProvider, CampaignWorkflowResource>();
        services.AddScoped<IWorkflowOutcomeHandler, CampaignWorkflowOutcome>();
        services.AddScoped<IResourceAccessProvider, CampaignResourceAccess>();
        services.AddOptions<EmailOptions>();
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        services.AddListExport<EmailCampaignDto>("Email_Campaign", CommunicationPermissions.CampaignRead, ["Search", "Status"],
            (f, page) =>
            {
                var status = f.Enum<EmailCampaignStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListEmailCampaignsQuery(page, f.Text("Search"), status.Value));
            },
            ListExports.Col<EmailCampaignDto>("Tiêu đề", r => r.Subject),
            ListExports.Col<EmailCampaignDto>("Gửi lúc", r => r.ScheduledAt, CellKind.DateTime),
            ListExports.Col<EmailCampaignDto>("Trạng thái", r => StatusLabels.Of(r.Status)),
            ListExports.Col<EmailCampaignDto>("Cập nhật lúc", r => r.UpdatedAt ?? r.CreatedAt, CellKind.DateTime));

        services.AddListExport<EmailTemplateDto>("Email_Template", CommunicationPermissions.TemplateRead, ["Search", "Module_Code", "Status"],
            (f, page) =>
            {
                var status = f.Enum<EmailTemplateStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListEmailTemplatesQuery(page, f.Text("Search"), f.Text("Module_Code"), status.Value));
            },
            ListExports.Col<EmailTemplateDto>("Mã", r => r.Code),
            ListExports.Col<EmailTemplateDto>("Tên", r => r.Name),
            ListExports.Col<EmailTemplateDto>("Phân hệ", r => r.ModuleCode),
            ListExports.Col<EmailTemplateDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        // Tin SMS / Zalo OA (500 tin mới nhất) – trạng thái kèm lỗi gần nhất như màn hình.
        services.AddArrayExport<ChannelMessageDto>("Channel_Message", CommunicationPermissions.ChannelMessageRead, ["Channel", "Status"],
            f =>
            {
                var channel = f.Enum<ChannelMessageChannel>("Channel");
                if (channel.IsFailure) return channel.Error;
                var status = f.Enum<ChannelMessageStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new Channels.ListChannelMessagesQuery(channel.Value, status.Value));
            },
            ListExports.Col<ChannelMessageDto>("Kênh", r => r.Channel switch
            {
                "Sms" => "SMS",
                "Zalo" => "Zalo OA",
                "Zalo_Template" => "Zalo mẫu (ZBS)",
                _ => r.Channel,
            }),
            ListExports.Col<ChannelMessageDto>("Người nhận", r => r.Address),
            ListExports.Col<ChannelMessageDto>("Nội dung", r => r.Body),
            ListExports.Col<ChannelMessageDto>("Căn cứ", r => r.SourceType),
            ListExports.Col<ChannelMessageDto>("Trạng thái", r => r.LastError is null ? StatusLabels.Of(r.Status) : $"{StatusLabels.Of(r.Status)}: {r.LastError}"),
            ListExports.Col<ChannelMessageDto>("Lần thử", r => r.AttemptCount, CellKind.Number),
            ListExports.Col<ChannelMessageDto>("Tạo lúc", r => r.CreatedAt, CellKind.DateTime));
    }
}
