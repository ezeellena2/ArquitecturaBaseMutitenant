using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Disabled;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
/// <summary>
/// La capa registra sus adaptadores; el esquema siempre se aporta. Desde la E11 el canal de Plataforma sale del número
/// conectado (la configuración solo lo crea al arrancar) y el webhook depende de sus dos secretos.
/// </summary>
public static class WhatsAppInfrastructureModule
{
    public static IServiceCollection AddWhatsAppModule(this IServiceCollection services, IConfiguration configuration)
    {
        AddModelAndDataExport(services);
        services.AddSingleton<IWhatsAppSignatureValidator, Webhook.WhatsAppSignatureValidator>();
        services.AddScoped<IWhatsAppWebhookReader, Webhook.WhatsAppWebhookReader>();
        services.AddSingleton<IWhatsAppWebhookReplay, Webhook.WhatsAppWebhookReplay>();
        services.AddSingleton<IWhatsAppInboundSettings, Inbound.WhatsAppInboundSettings>();
        services.AddSingleton<Inbound.WhatsAppInboundDrain>();
        services.AddScoped<Inbound.WhatsAppFlowFileCapture>();
        services.AddSingleton<IWhatsAppInboundDrain>(provider => provider.GetRequiredService<Inbound.WhatsAppInboundDrain>());
        AddInboundCopySwitches(services);
        services.AddScoped<IBackgroundSafetyNetParticipant, Inbound.WhatsAppInboundSafetyNetParticipant>();
        services.AddQueuedMessageListener("whatsapp", maxParallelMessages: 2, ProcessesInbound);
        AddTurnQueues(services);
        // El drenaje de la entrada baja de Meta los archivos de Flow: va en su cola, fuera de work (KAN-695). DrainGate deja uno por copia.
        services.AddQueuedMessageListener(WhatsAppModule.InboundQueueName, maxParallelMessages: 1, ProcessesInbound);
        AddBackgroundJobs(services);
        AddBroadcasts(services);
        services.AddScoped<IWhatsAppSettingsRepository, WhatsAppSettingsRepository>();
        services.AddScoped<IWhatsAppSettingsReader, WhatsAppSettingsReader>();
        services.AddReportDataset<WhatsAppChatDatasetSource>();
        services.AddScoped<IWhatsAppChatRetentionRepository, WhatsAppChatRetentionRepository>();
        services.AddSingleton<IWhatsAppSystemTemplates>(provider => provider.GetRequiredService<WhatsAppTemplateCatalog>());
        services.AddScoped<IWhatsAppTemplateRepository, WhatsAppTemplateRepository>();
        services.AddScoped<IPlatformWhatsAppTemplateRepository, PlatformWhatsAppTemplateRepository>();
        services.AddScoped<IWhatsAppTemplateStateRepository, WhatsAppTemplateStateRepository>();
        services.AddScoped<IWhatsAppTemplateReader, WhatsAppTemplateReader>();
        services.AddScoped<IWhatsAppRateReader, WhatsAppRateReader>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Persistence.IModuleDataSeedContributor, WhatsAppRateSeed>();
        services.AddScoped<IWhatsAppContactRepository, WhatsAppContactRepository>();
        services.AddScoped<IWhatsAppMessageRepository, WhatsAppMessageRepository>();
        services.AddScoped<IWhatsAppCodeQuotaRepository, WhatsAppCodeQuotaRepository>();
        services.AddSingleton<IWhatsAppChannelSettings, WhatsAppChannelSettings>();
        services.AddSingleton<WhatsAppTemplateCatalog>();
        services.AddScoped<IWhatsAppTemplateRenderer, WhatsAppTemplateRenderer>();
        services.AddScoped<IWhatsAppChannelRepository, WhatsAppChannelRepository>();
        AddChannelReaders(services);
        services.AddScoped<IWhatsAppChannelPinReader, WhatsAppChannelPinReader>();
        services.AddScoped<IWhatsAppChatRepository, WhatsAppChatRepository>();
        services.AddScoped<IWhatsAppAssistantActionRepository, WhatsAppAssistantActionRepository>();
        services.AddScoped<IWhatsAppAssistantTurnReader, WhatsAppAssistantTurnReader>();
        services.AddScoped<IWhatsAppAssistantLabelReader, WhatsAppAssistantLabelReader>();
        services.AddScoped<WhatsAppAttentionRepository>();
        services.AddScoped<IWhatsAppAttentionRepository>(provider => provider.GetRequiredService<WhatsAppAttentionRepository>());
        services.AddScoped<IWhatsAppAttentionReader>(provider => provider.GetRequiredService<WhatsAppAttentionRepository>());
        services.AddScoped<IWhatsAppUnansweredTopicRepository, WhatsAppUnansweredTopicRepository>();
        services.AddScoped<IConversationTopicStore<WhatsAppUnansweredTopic>>(provider => provider.GetRequiredService<IWhatsAppUnansweredTopicRepository>());
        services.AddScoped<IConversationTopicActionReader<WhatsAppUnansweredTopic>, ConversationTopicActionReader<WhatsAppUnansweredTopic>>();
        services.AddScoped<IWhatsAppFormActionReader, WhatsAppFormActionReader>();
        services.AddScoped<IWhatsAppChatUploadReader, WhatsAppChatUploadReader>();
        services.AddScoped<IWhatsAppChatFileRepository, WhatsAppChatFileRepository>();
        services.AddScoped<IWhatsAppChatAudioReader, WhatsAppChatAudioReader>();
        services.AddScoped<IWhatsAppFormDocumentReader, WhatsAppFormDocumentReader>();
        services.AddScoped<IPlatformWhatsAppChatRepository, PlatformWhatsAppChatRepository>();
        services.AddScoped<Application.Interfaces.Integrations.Platform.IAccountSuspensionObserver, WhatsAppAccountSuspensionObserver>();
        services.AddScoped<IWhatsAppCustomerRepository, WhatsAppCustomerRepository>();
        services.AddScoped<IWhatsAppBotRepository, WhatsAppBotRepository>();
        services.AddScoped<IPlatformWhatsAppBotRepository, PlatformWhatsAppBotRepository>();
        services.AddScoped<IWhatsAppBotReader, WhatsAppBotReader>();
        services.AddScoped<IWhatsAppTeamRepository, WhatsAppTeamRepository>();
        services.AddScoped<IPlatformWhatsAppTeamRepository, PlatformWhatsAppTeamRepository>();
        services.AddScoped<IWhatsAppTeamReader, WhatsAppTeamReader>();
        services.AddScoped<IWhatsAppConversationReader, WhatsAppConversationReader>();
        services.AddScoped<IWhatsAppChatFileReader, WhatsAppChatFileReader>();
        services.AddScoped<IWhatsAppTeamNoticeRepository, WhatsAppTeamNoticeRepository>();
        services.AddScoped<IWhatsAppContactReader, WhatsAppContactReader>();
        services.AddScoped<StructuredData.IStructuredContactNameProjection, WhatsAppContactNameProjection>();
        services.AddScoped<IWhatsAppConversationLinkRepository, WhatsAppConversationLinkRepository>();
        services.AddScoped<IWhatsAppConversationLinkReader, WhatsAppConversationLinkReader>();
        services.AddScoped<IPersonalWhatsAppChatReader, PersonalWhatsAppChatReader>();
        services.AddScoped<IWhatsAppFlowBindingRepository, WhatsAppFlowBindingRepository>();
        services.AddScoped<IWhatsAppFlowBindingReader, WhatsAppFlowBindingReader>();
        services.AddScoped<IWhatsAppFlowSessionRepository, WhatsAppFlowSessionRepository>();
        services.AddScoped<IWhatsAppFlowSessionReader, WhatsAppFlowSessionReader>();
        services.AddSingleton<Application.Modules.WhatsApp.Interfaces.Integrations.IWhatsAppContactSpreadsheet, WhatsAppContactSpreadsheet>();
        services.AddScoped<Application.Modules.WhatsApp.Interfaces.Integrations.IWhatsAppWaitingEmailRenderer, Email.WhatsAppWaitingEmailRenderer>();
        services.AddSingleton<IWhatsAppTokenProtector, WhatsAppTokenProtector>();
        services.AddScoped<WhatsAppChannelCredentials>();
        services.AddSingleton<WhatsAppPlatformChannelState>();
        services.AddSingleton<IWhatsAppChannelCache>(provider => provider.GetRequiredService<WhatsAppPlatformChannelState>());
        services.AddHostedService<WhatsAppPlatformChannelBootstrap>();
        // ADR 0066: lo que no salió se reintenta dos veces como mucho; una clave propia de MaxAttempts en la configuración manda.
        // Configurar solo la espera del canal conserva el tope: la entrada se rehace con la espera que trae.
        services.PostConfigure<Application.Configuration.Messaging.OutboxOptions>(outbox =>
        {
            var own = outbox.Channels.GetValueOrDefault("whatsapp");
            if (own?.MaxAttempts is not null) return;
            outbox.Channels["whatsapp"] = new Application.Configuration.Messaging.OutboxChannelOptions
            {
                DeliveryTimeoutSeconds = own?.DeliveryTimeoutSeconds,
                MaxAttempts = WhatsAppCloudClient.MaxAttempts,
            };
        });
        var outboxOptions = new Application.Configuration.Messaging.OutboxOptions();
        configuration.GetSection(Application.Configuration.Messaging.OutboxOptions.SectionName).Bind(outboxOptions);
        var deliveryTimeout = outboxOptions.DeliveryTimeoutFor("whatsapp");
        if (deliveryTimeout <= TimeSpan.Zero) deliveryTimeout = TimeSpan.FromSeconds(new Application.Configuration.Messaging.OutboxOptions().DeliveryTimeoutSeconds);
        // Los números de las organizaciones envían aunque Plataforma no tenga uno (decisión 7 de la E11).
        var metaGraphBaseUri = new Uri("https://graph.facebook.com/");
        // Igual a la espera del canal whatsapp del Outbox: no corta a los 10 s lo que tarda entre 10 y 15 s.
        services.AddExternalHttpClient<WhatsAppCloudClient>(
            ExternalHttpProfile.ProviderApi,
            client => { client.BaseAddress = metaGraphBaseUri; client.Timeout = TimeSpan.FromSeconds(60); },
            resilienceTimeout: deliveryTimeout);
        // El canje del alta lleva el secreto de la app y el código en la consulta: no registra URLs ni reintenta.
        var templateTimeout = TimeSpan.FromSeconds(30);
        services.AddExternalHttpClient<IWhatsAppGraphClient, WhatsAppGraphClient>(
            ExternalHttpProfile.ProviderApi,
            client => { client.BaseAddress = metaGraphBaseUri; client.Timeout = templateTimeout; });
        // Las plantillas: crear y borrar no se reintentan; la lista, sí, como cualquier GET. Cada intento espera lo mismo que el
        // cliente, no los 10 s de la resiliencia común (KAN-16).
        services.AddExternalHttpClient<IWhatsAppTemplateClient, WhatsAppTemplateClient>(
            ExternalHttpProfile.ProviderApi,
            client => { client.BaseAddress = metaGraphBaseUri; client.Timeout = templateTimeout; },
            resilienceTimeout: templateTimeout);
        services.AddExternalHttpClient<IWhatsAppFlowClient, WhatsAppFlowClient>(
            ExternalHttpProfile.ProviderApi,
            client => { client.BaseAddress = metaGraphBaseUri; client.Timeout = templateTimeout; },
            resilienceTimeout: templateTimeout);
        services.AddExternalHttpClient(
            WhatsAppFlowClient.AssetClientName,
            ExternalHttpProfile.ExternalMediaNoRedirect,
            client => client.Timeout = templateTimeout);
        services.AddExternalHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>(
            ExternalHttpProfile.ExternalMediaNoRedirect,
            client => client.BaseAddress = metaGraphBaseUri)
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) =>
            {
                // Cada pedido lleva la credencial de su propia WABA. El CDN no comparte cookies entre organizaciones.
                if (handler is SocketsHttpHandler sockets) sockets.UseCookies = false;
            });
        services.AddScoped<IChannelSender, WhatsAppChannelSender>();
        var section = configuration.GetSection(WhatsAppOptions.SectionName);
        var configured = !string.IsNullOrWhiteSpace(section[nameof(WhatsAppOptions.PhoneNumberId)]);
        var webhook = !string.IsNullOrWhiteSpace(section[nameof(WhatsAppOptions.AppSecret)])
            && !string.IsNullOrWhiteSpace(section[nameof(WhatsAppOptions.VerifyToken)]);
        var exporter = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is "GetDocument.Insider";
        services.AddOptions<WhatsAppOptions>().Bind(section).Configure(options =>
        {
            var countries = section.GetSection(nameof(WhatsAppOptions.AllowedCountries));
            // Bind appends to initialized arrays; configured countries replace the default.
            if (countries.Exists()) options.AllowedCountries = countries.Get<string[]>() ?? [];
            var mediaHosts = section.GetSection(nameof(WhatsAppOptions.MediaHosts));
            if (mediaHosts.Exists()) options.MediaHosts = mediaHosts.Get<string[]>() ?? [];
        }).ValidateDataAnnotations();
        if (!exporter)
            services.AddOptions<WhatsAppOptions>().ValidateOnStart();
        services.AddSingleton<IValidateOptions<WhatsAppOptions>, WhatsAppOptionsValidator>();
        // El exportador de OpenAPI arma el host sin base: ahí el canal queda apagado.
        if (exporter) services.AddSingleton<IWhatsAppAvailability, DisabledWhatsAppAvailability>();
        else services.AddSingleton<IWhatsAppAvailability, WhatsAppAvailability>();
        services.AddHealthChecks().AddCheck<WhatsAppHealthCheck>("whatsapp");
        if (configured && !webhook) services.AddHostedService<WhatsAppWebhookOffNotice>();
        return services;
    }

    private static void AddModelAndDataExport(IServiceCollection services)
    {
        services.AddSingleton<IPersistenceModelContributor, WhatsAppModelContributor>();
        services.AddScoped<IAccountDataExportSource, WhatsAppDataExportSource>();
        services.AddScoped<IExportOrganizationSource, WhatsAppDataExportSource>();
    }

    // Las colas y los turnos por organización del bot, las descargas, las transcripciones y los avisos copiados (KAN-706).
    private static void AddBackgroundJobs(IServiceCollection services)
    {
        services.AddScheduledJob<Retention.WhatsAppMessageRetentionJob>();
        services.AddScheduledJob<WhatsAppFlowSessionCleanupJob>();
        services.AddScoped<IBackgroundSafetyNetParticipant, WhatsAppWaitingNoticeSafetyNetParticipant>();
        AddTemplateSync(services);
        services.AddScoped<IBackgroundSafetyNetParticipant, WhatsAppBroadcastSafetyNetParticipant>();
        services.AddScoped<IBackgroundSafetyNetParticipant, WhatsAppFlowRetirementSafetyNetParticipant>();
        services.AddScoped<ILocalDispatchRecovery, WhatsAppChatMediaRescueJob>();
        services.AddScoped<ILocalDispatchRecovery, WhatsAppTurnRescueJob>();
    }

    private static void AddChannelReaders(IServiceCollection services)
    {
        services.AddKeyedScoped<IChannelReceiptSender, WhatsAppChannelSender>(ServiceRequestReplyKey.Channel);
        services.AddScoped<IServiceRequestContactReader, WhatsAppServiceRequestContactReader>();
        services.AddScoped<IWhatsAppServiceRequestReader, WhatsAppServiceRequestReader>();
        services.AddScoped<IWhatsAppAssistantAccessRepository, WhatsAppAssistantAccessRepository>();
        services.AddSingleton(new ChannelServiceFailures("whatsapp",
            [WhatsAppSendFailures.Unavailable, WhatsAppSendFailures.RateLimited,
                WhatsAppSendFailures.TokenInvalid, WhatsAppSendFailures.PermissionMissing]));
        services.AddScoped<IWhatsAppChannelReader, WhatsAppChannelReader>();
        services.AddScoped<IWhatsAppServiceNoticeReader, WhatsAppServiceNoticeReader>();
        services.AddScoped<IChannelSender, WhatsAppServiceNoticeReplySender>();
        services.AddScoped<WhatsAppAssistantOrganizationScope>();
        services.AddScoped<IWhatsAppAssistantConsentRepository, WhatsAppAssistantConsentRepository>();
        services.AddScoped<IWhatsAppAssistantConsentReader, WhatsAppAssistantConsentReader>();
        services.AddScoped<IWhatsAppAssistantConsentPolicy, WhatsAppAssistantConsentPolicy>();
        services.AddScoped<WhatsAppAssistantChatReader>();
        services.AddScoped<IWhatsAppAssistantAccessReader, WhatsAppAssistantAccessReader>();
        services.AddScoped<IWhatsAppAccountReader, WhatsAppFlowAccountReader>();
    }

    private static void AddBroadcasts(IServiceCollection services)
    {
        services.AddScoped<IWhatsAppBroadcastRepository, WhatsAppBroadcastRepository>();
        services.AddScoped<IWhatsAppBroadcastDeliveryReader, WhatsAppBroadcastDeliveryReader>();
        services.AddScoped<IWhatsAppBroadcastReader, WhatsAppBroadcastReader>();
        services.AddScoped<IWorkBacklogReader, WhatsAppBroadcastBacklogReader>();
        services.AddScoped<IStuckWorkCaseReader, WhatsAppBroadcastCaseReader>();
        services.AddScoped<WhatsAppBroadcastPacer>();
    }

    private static void AddTurnQueues(IServiceCollection services)
    {
        // El bot primero (KAN-706): las transcripciones, que tardan minutos y llegan en ráfaga, van en su cola con un turno por
        // organización; el bot corre hasta 4 turnos por organización, en una cola con el doble de lugares (ADR 0080).
        services.AddQueuedMessageListener(WhatsAppModule.AssistantQueueName, maxParallelMessages: WhatsAppModule.AssistantParallelMessages, ProcessesInbound);
        services.AddQueuedMessageListener(WhatsAppModule.TranscriptionQueueName, maxParallelMessages: 2, ProcessesInbound);
        services.AddOrganizationTurn<Application.Modules.WhatsApp.Models.DownloadChatMedia>();
        services.AddOrganizationTurn<Application.Modules.WhatsApp.Models.RunWhatsAppAssistantTurns>();
        services.AddOrganizationTurn<Application.Modules.WhatsApp.Models.TranscribeWhatsAppChatAudios>();
        services.AddOrganizationTurn<Application.Modules.WhatsApp.Models.CopyWhatsAppFormActionNotices>();
        services.AddScoped<IWhatsAppTurnReader, WhatsAppTurnReader>();
    }

    // Solo work comparte la suscripción con otros módulos. Las colas dedicadas se habilitan por cola.
    private static void AddInboundCopySwitches(IServiceCollection services)
    {
        services.AddQueuedMessageCopySwitch<Application.Modules.WhatsApp.Models.CheckWhatsAppWaitingNotices>(ProcessesInbound);
        services.AddQueuedMessageCopySwitch<Application.Modules.WhatsApp.Models.ResendLostFlowReply>(ProcessesInbound);
    }

    private static bool ProcessesInbound(IServiceProvider provider) =>
        provider.GetRequiredService<IOptions<WhatsAppOptions>>().Value.ProcessInboundInBackground;

    private static void AddTemplateSync(IServiceCollection services)
    {
        services.AddScheduledJob<WhatsAppTemplateSyncJob>();
        services.AddScoped<IWhatsAppTemplateRefreshRepository, WhatsAppTemplateRefreshRepository>();
    }
}

/// <summary>Avisa en el registro al arrancar que nadie va a recibir lo que manda Meta, porque faltan las claves del webhook.</summary>
internal sealed partial class WhatsAppWebhookOffNotice(ILogger<WhatsAppWebhookOffNotice> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) { WebhookDisabled(logger); return Task.CompletedTask; }
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp webhook disabled: configure WhatsApp:AppSecret and WhatsApp:VerifyToken together.")]
    private static partial void WebhookDisabled(ILogger logger);
}
