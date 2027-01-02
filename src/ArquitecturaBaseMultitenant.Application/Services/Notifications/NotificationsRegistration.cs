using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Registra la campana. Cada área, y cada módulo en su propio registro, suma sus fuentes de avisos.</summary>
internal static class NotificationsRegistration
{
    internal static IServiceCollection AddNotifications(this IServiceCollection services)
    {
        services.AddScoped<IAssistantScreenSource, NotificationScreenSource>();
        services.AddScoped<NotificationListBuilder>();
        services.AddScoped<NoticeHistoryBuilder>();
        services.AddScoped<NotificationReadWriter>();
        services.AddScoped<INoticeHistoryWriter, NoticeHistoryWriter>();
        services.AddScoped<INoticeHistoryService, NoticeHistoryService>();
        services.AddScoped<INotificationSource, NoticeHistoryNotificationSource>();
        services.AddScoped<ILiveNoticeTopicGuard, NoticeHistoryLiveNoticeGuard>();
        services.AddScoped<IMembershipEndParticipant, NoticeEntriesMembershipEndParticipant>();
        services.AddScoped<IReadCapabilitySource, NoticeReadSource>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<ILiveNoticeService, LiveNoticeService>();
        services.AddScoped<INotificationSource, PersonalLoginMethodNotificationSource>();
        services.AddScoped<INotificationSource, OrganizationPendingNotificationSource>();
        services.AddScoped<INotificationSource, RecoveryRequestedNotificationSource>();
        services.AddScoped<INotificationSource, ModuleRequestNotificationSource>();
        services.AddScoped<IAccountDeletionParticipant, NotificationReadDeletionParticipant>();
        return services;
    }
}
