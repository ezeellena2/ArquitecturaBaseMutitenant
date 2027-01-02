using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

/// <summary>Servicios de los pedidos y de la recuperación del recibo sin repetir el alta.</summary>
public static partial class HelpdeskModule
{
    private static void AddRequestServices(this IServiceCollection services)
    {
        services.AddScoped<HelpdeskAccessGuard>();
        services.AddScoped<HelpdeskInterventionGuard>();
        services.AddScoped<HelpdeskInterventionWriter>();
        services.AddScoped<IHelpdeskInterventionService, HelpdeskInterventionService>();
        services.AddScoped<IHelpdeskDeletionService, HelpdeskDeletionService>();
        services.AddScoped<IHelpdeskSimilarService, HelpdeskSimilarService>();
        services.AddScoped<HelpdeskChannelWriter>();
        services.AddScoped<IHelpdeskJoinService, HelpdeskJoinService>();
        services.AddScoped<IHelpdeskConversationService, HelpdeskConversationService>();
        services.AddScoped<IDurableIdempotencyContributor, HelpdeskMessageIdempotencyContributor>();
        services.AddScoped<HelpdeskSubmissionGuard>();
        services.AddScoped<HelpdeskFileUseContributor>();
        services.AddScoped<IFileUseContributor>(provider => provider.GetRequiredService<HelpdeskFileUseContributor>());
        services.AddScoped<HelpdeskVideoUseContributor>();
        services.AddScoped<IFileUseContributor>(provider => provider.GetRequiredService<HelpdeskVideoUseContributor>());
        services.AddScoped<HelpdeskVideoPlatformGuard>();
        services.AddScoped<HelpdeskVideoDeliveryGuard>();
        services.AddScoped<HelpdeskVideoPlaybackGuard>();
        services.AddScoped<HelpdeskVideoProofGuard>();
        services.AddScoped<HelpdeskVideoUploadGuard>();
        services.AddScoped<IHelpdeskVideoPlaybackService, HelpdeskVideoPlaybackService>();
        services.AddScoped<IHelpdeskVideoUploadService, HelpdeskVideoUploadService>();
        services.AddScoped<IHelpdeskVideoReservationService, HelpdeskVideoReservationService>();
        services.AddScoped<IDurableIdempotencyContributor, HelpdeskVideoIdempotencyContributor>();
        services.AddScoped<HelpdeskCaptureWriter>();
        services.AddScoped<PlatformHelpdeskAccessGuard>();
        services.AddScoped<IPlatformHelpdeskDetailService, PlatformHelpdeskDetailService>();
        services.AddScoped<IPlatformHelpdeskService, PlatformHelpdeskService>();
        services.AddScoped<IHelpdeskInboxService, HelpdeskInboxService>();
        services.AddScoped<INotificationSource, HelpdeskDeliveryNotificationSource>();
        services.AddScoped<HelpdeskLiveNoticeIssuer>();
        services.AddScoped<ILiveNoticeTopicGuard, HelpdeskLiveNoticeGuard>();
        services.AddScoped<HelpdeskHistoryWriter>();
        services.AddScoped<IHelpdeskDeliveryService, HelpdeskDeliveryService>();
        services.AddScoped<IHelpdeskSyncStep, HelpdeskDeliveryStep>();
        services.AddScoped<IHelpdeskOutgoingService, HelpdeskOutgoingService>();
        services.AddScoped<IHelpdeskSyncStep, HelpdeskConversationDeliveryStep>();
        services.AddHelpdeskPrivacy();
        services.AddHelpdeskSync();
        services.AddScoped<HelpdeskRequestService>();
        services.AddScoped<IHelpdeskRequestService>(sp => sp.GetRequiredService<HelpdeskRequestService>());
        services.AddScoped<IHelpdeskChatOrderService>(sp => sp.GetRequiredService<HelpdeskRequestService>());
        services.AddScoped<HelpdeskChatRouteResolver>();
        services.AddScoped<IHelpdeskChatChannel, HelpdeskChatChannelResolver>();
        services.AddScoped<IHelpdeskChatSource, HelpdeskChatSource>();
        services.AddScoped<HelpdeskChatOrderRequester>();
        services.AddScoped<HelpdeskChatReplyIssuer>();
        services.AddScoped<IServiceRequestIntake, HelpdeskChatWriter>();
        services.AddScoped<IServiceRequestReplySource, HelpdeskChatReplyBuilder>();
        services.AddScoped<IHelpdeskMessageQueryService, HelpdeskMessageQueryService>();
        services.AddScoped<IHelpdeskRequestQueryService, HelpdeskRequestQueryService>();
        services.AddScoped<IDurableIdempotencyContributor, HelpdeskRequestIdempotencyContributor>();
    }
}
