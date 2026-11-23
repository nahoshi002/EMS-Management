using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Application.Notifications;
using Ems.Modules.Communication.Application.Sending;
using Ems.Modules.Communication.Contracts;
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
        return services;
    }
}
