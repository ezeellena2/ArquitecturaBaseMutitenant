using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Disabled;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using Microsoft.Extensions.Http.Resilience;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
/// <summary>
/// La capa registra sus adaptadores; el esquema siempre se aporta. Desde la E11 el canal de Plataforma sale del número
/// conectado (la configuración solo lo crea al arrancar) y el webhook depende de sus dos secretos.
/// </summary>
public static class WhatsAppInfrastructureModule
{
    public static IServiceCollection AddWhatsAppModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IPersistenceModelContributor, WhatsAppModelContributor>();
        services.AddSingleton<IWhatsAppSignatureValidator, Webhook.WhatsAppSignatureValidator>();
        services.AddScoped<IWhatsAppWebhookReader, Webhook.WhatsAppWebhookReader>();
        services.AddSingleton<IWhatsAppWebhookReplay, Webhook.WhatsAppWebhookReplay>();
        services.AddSingleton<IWhatsAppInboundSettings, Inbound.WhatsAppInboundSettings>();
        services.AddSingleton<Inbound.WhatsAppInboundDrain>();
        services.AddSingleton<IWhatsAppInboundDrain>(provider => provider.GetRequiredService<Inbound.WhatsAppInboundDrain>());
        // Una copia con la entrada apagada devuelve la señal a la cola para las que la procesan, en vez de confirmarla sin drenar.
        services.AddQueuedMessageCopySwitch<Application.Modules.WhatsApp.Models.DrainWhatsAppInbound>(
            static provider => provider.GetRequiredService<IOptions<WhatsAppOptions>>().Value.ProcessInboundInBackground);
        services.AddScheduledJob<Inbound.WhatsAppInboundRescueJob>();
        services.AddScheduledJob<Retention.WhatsAppMessageRetentionJob>();
        services.AddScheduledJob<WhatsAppFlowSessionCleanupJob>();
        services.AddScheduledJob<WhatsAppWaitingNoticeJob>();
        services.AddScheduledJob<WhatsAppTemplateSyncJob>();
        services.AddScheduledJob<WhatsAppBroadcastJob>();
        services.AddScheduledJob<WhatsAppFlowDeprecationJob>();
        services.AddScoped<IWhatsAppBroadcastRepository, WhatsAppBroadcastRepository>();
        services.AddScoped<IWhatsAppSettingsRepository, WhatsAppSettingsRepository>();
        services.AddScoped<IWhatsAppSettingsReader, WhatsAppSettingsReader>();
        services.AddReportDataset<WhatsAppChatDatasetSource>();
        services.AddScoped<IWhatsAppChatRetentionRepository, WhatsAppChatRetentionRepository>();
        services.AddScoped<IWhatsAppBroadcastReader, WhatsAppBroadcastReader>();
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
        services.AddSingleton<IWhatsAppQuotaIpHasher, WhatsAppQuotaIpHasher>();
        services.AddSingleton<IWhatsAppChannelSettings, WhatsAppChannelSettings>();
        services.AddSingleton<WhatsAppTemplateCatalog>();
        services.AddScoped<IWhatsAppTemplateRenderer, WhatsAppTemplateRenderer>();
        services.AddScoped<IWhatsAppChannelRepository, WhatsAppChannelRepository>();
        services.AddScoped<IWhatsAppChannelReader, WhatsAppChannelReader>();
        services.AddScoped<IWhatsAppChannelPinReader, WhatsAppChannelPinReader>();
        services.AddScoped<IWhatsAppChatRepository, WhatsAppChatRepository>();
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
        services.AddScoped<IWhatsAppTeamNoticeRepository, WhatsAppTeamNoticeRepository>();
        services.AddScoped<IWhatsAppContactReader, WhatsAppContactReader>();
        services.AddScoped<IWhatsAppConversationLinkRepository, WhatsAppConversationLinkRepository>();
        services.AddScoped<IWhatsAppConversationLinkReader, WhatsAppConversationLinkReader>();
        services.AddScoped<IWhatsAppFlowBindingRepository, WhatsAppFlowBindingRepository>();
        services.AddScoped<IWhatsAppFlowBindingReader, WhatsAppFlowBindingReader>();
        services.AddScoped<IWhatsAppFlowSessionRepository, WhatsAppFlowSessionRepository>();
        services.AddScoped<IWhatsAppFlowSessionReader, WhatsAppFlowSessionReader>();
        services.AddSingleton<Application.Modules.WhatsApp.Interfaces.Integrations.IWhatsAppContactSpreadsheet, WhatsAppContactSpreadsheet>();
        services.AddScoped<Application.Modules.WhatsApp.Interfaces.Integrations.IWhatsAppWaitingEmailRenderer, Email.WhatsAppWaitingEmailRenderer>();
        services.AddSingleton<IWhatsAppTokenProtector, WhatsAppTokenProtector>();
        services.AddScoped<WhatsAppChannelCredentials>();
        services.AddScoped<WhatsAppBroadcastPacer>();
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
        // La API de reemplazo sigue experimental en Extensions 10; limita la supresión a esta composición.
#pragma warning disable EXTEXP0001
        // Igual a la espera del canal whatsapp del Outbox: no corta a los 10 s lo que tarda entre 10 y 15 s.
        services.AddHttpClient<WhatsAppCloudClient>(client => { client.BaseAddress = new Uri("https://graph.facebook.com/"); client.Timeout = TimeSpan.FromSeconds(60); })
            .RemoveAllLoggers()
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(resilience => ConfigureMetaResilience(resilience, deliveryTimeout));
        // El canje del alta lleva el secreto de la app y el código en la consulta: no registra URLs ni reintenta.
        services.AddHttpClient<IWhatsAppGraphClient, WhatsAppGraphClient>(client => { client.BaseAddress = new Uri("https://graph.facebook.com/"); client.Timeout = TimeSpan.FromSeconds(30); })
            .RemoveAllLoggers()
            .RemoveAllResilienceHandlers();
        // Las plantillas: crear y borrar no se reintentan; la lista, sí, como cualquier GET. Cada intento espera lo mismo que el
        // cliente, no los 10 s de la resiliencia común (KAN-16).
        var templateTimeout = TimeSpan.FromSeconds(30);
        services.AddHttpClient<IWhatsAppTemplateClient, WhatsAppTemplateClient>(client => { client.BaseAddress = new Uri("https://graph.facebook.com/"); client.Timeout = templateTimeout; })
            .RemoveAllLoggers()
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(resilience => ConfigureMetaResilience(resilience, templateTimeout));
        services.AddHttpClient<IWhatsAppFlowClient, WhatsAppFlowClient>(client => { client.BaseAddress = new Uri("https://graph.facebook.com/"); client.Timeout = templateTimeout; })
            .RemoveAllLoggers()
            .RemoveAllResilienceHandlers()
            .AddStandardResilienceHandler(resilience => ConfigureMetaResilience(resilience, templateTimeout));
        services.AddHttpClient(WhatsAppFlowClient.AssetClientName, client => client.Timeout = templateTimeout)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers()
            .RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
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

    /// <summary>
    /// La resiliencia de los clientes de Meta que la llevan (KAN-16): un POST o un DELETE no se reintentan, el intento y el
    /// total esperan <paramref name="timeout"/> y el circuito no se abre nunca, porque sería uno solo para todas las
    /// organizaciones: una cuenta caída frenaría los envíos, las plantillas y las difusiones de las demás.
    /// </summary>
    private static void ConfigureMetaResilience(HttpStandardResilienceOptions resilience, TimeSpan timeout)
    {
        resilience.Retry.DisableForUnsafeHttpMethods();
        resilience.AttemptTimeout.Timeout = timeout;
        resilience.TotalRequestTimeout.Timeout = timeout;
        // Las opciones piden un muestreo del circuito de al menos el doble de la espera de cada intento.
        resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromTicks(timeout.Ticks * 2);
        resilience.CircuitBreaker.ShouldHandle = static _ => ValueTask.FromResult(false);
    }
}
internal sealed partial class WhatsAppWebhookOffNotice(ILogger<WhatsAppWebhookOffNotice> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) { WebhookDisabled(logger); return Task.CompletedTask; }
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp webhook disabled: configure WhatsApp:AppSecret and WhatsApp:VerifyToken together.")]
    private static partial void WebhookDisabled(ILogger logger);
}
