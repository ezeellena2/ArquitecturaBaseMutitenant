using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Dns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Phones;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Conversations;
using ArquitecturaBaseMultitenant.Infrastructure.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using ArquitecturaBaseMultitenant.Infrastructure.Speech;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Identity.OpenIddict;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Identity.Deletion;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure;

/// <summary>Compone los adaptadores de Infrastructure para que Application use persistencia, identidad, mensajería y caché a través de sus puertos. Elige las implementaciones según la configuración del host.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<Files.LocalFileStoreOptions>()
            .Configure(options => options.RootPath = Path.Combine(environment.ContentRootPath, ".local", "private-files"))
            .BindConfiguration("Files");
        AddPrivateStorage(services);
        services.AddSingleton<ITimeZoneService, TimeZoneService>();
        services.AddSingleton<IPhoneNumberDisplayFormatter, LibPhoneNumberDisplayFormatter>();
        services.AddSingleton<IPhoneNumberParser, LibPhoneNumberParser>();
        services.AddScoped<IJiraConnectionProofStore, JiraConnectionProofStore>();
        services.AddScoped<IJiraAccountClient, JiraAccountClient>();
        AddExternalClients(services);
        services.AddOptions<LoginCodeHashOptions>()
            .BindConfiguration(LoginCodeHashOptions.SectionName)
            .ValidateDataAnnotations();
        var platformRecovery = services.AddOptions<PlatformRecoveryHashOptions>()
            .BindConfiguration(PlatformRecoveryHashOptions.SectionName)
            .ValidateDataAnnotations();
        // La exportación OpenAPI arma el host sin user-secrets ni secretos reales.
        if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is not "GetDocument.Insider")
        {
            platformRecovery.ValidateOnStart();
        }
        services.AddSingleton<ILoginCodeGenerator, LoginCodeGenerator>();
        services.AddSingleton<ILoginCodeHasher, LoginCodeHasher>();
        services.AddSingleton<IPrivacyKeyHasher, PrivacyKeyHasher>();
        services.AddSingleton<ISecureTokenGenerator, SecureTokenGenerator>();
        services.AddSingleton<IPayloadProtector, PayloadProtector>();
        services.AddSingleton<IInvitationTokenProtector, InvitationTokenProtector>();
        services.AddSingleton<IPlatformFactorSecrets, PlatformFactorSecrets>();
        services.AddCaching(configuration);
        services.AddSingleton<RedisLiveNoticeHub>();
        services.AddSingleton<ILiveNoticeFeed>(provider => provider.GetRequiredService<RedisLiveNoticeHub>());
        services.AddScoped<ILiveNoticeOutbox, LiveNoticeOutbox>();
        services.AddScoped<ILiveNoticeTokenReader, LiveNoticeTokenReader>();

        services.AddPersistence(configuration);
        services.AddFeatures(configuration);
        services.AddIdentityServices(configuration, environment);
        AddLegalDataServices(services);
        services.AddScoped<IAccountDeletionParticipant, OutboxDeletionParticipant>();
        services.AddScoped<EngagementCopyDeletion>();
        services.AddScoped<IConsumerCopyDeletion>(provider => provider.GetRequiredService<EngagementCopyDeletion>());
        services.AddScoped<IAccountDeletionParticipant, EngagementDeletionParticipant>();
        // La exportación OpenAPI no atiende requests ni tiene claves de firma o base de datos.
        if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is not "GetDocument.Insider")
        {
            services.AddOpenIddictServer(configuration, environment);
        }
        services.AddMessaging(configuration);
        services.AddEmail(configuration, environment);
        services.AddBackgroundJobs();
        services.AddScheduling(configuration, environment);
        AddStartupRecovery(services);
        AddCoreScheduledJobs(services);
        // El borrado de archivos liberados espera al almacén externo: va en su cola, fuera de work (KAN-698).
        services.AddQueuedMessageListener(Application.Models.Messaging.CoreQueueNames.Files, maxParallelMessages: 2);
        services.AddQueues(configuration, environment);
        services.AddStructuredData();
        services.AddConversationPorts();
        AddCapabilityScopes(services);
        // El único motor de reportes: cada área registra su consulta base como IReportDatasetQuery junto a su IReportDatasetSource.
        services.AddScoped<Application.Interfaces.Integrations.Capabilities.IReportExecutor, Reports.SemanticReportExecutor>();
        services.AddReportDataset<Persistence.Readers.MemberDatasetSource>();
        services.AddReportDataset<Persistence.Readers.AuditEntryDatasetSource>();

        // El exportador construye el host sin PostgreSQL; solo allí usa el JSON que alimenta el seed.
        if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is "GetDocument.Insider")
        {
            services.AddSingleton<JsonReferenceDataCatalog>();
            services.AddSingleton<ICurrencyCatalog>(provider => provider.GetRequiredService<JsonReferenceDataCatalog>());
            services.AddSingleton<ICountryCatalog>(provider => provider.GetRequiredService<JsonReferenceDataCatalog>());
            services.AddSingleton<ITimeZoneCatalog>(provider => provider.GetRequiredService<JsonReferenceDataCatalog>());
            services.AddSingleton<ICultureCatalog>(provider => provider.GetRequiredService<JsonReferenceDataCatalog>());
            services.AddSingleton<ITaxIdTypeCatalog>(provider => provider.GetRequiredService<JsonReferenceDataCatalog>());
        }

        // El exportador OpenAPI construye el host sin conexiones de Aspire.
        if (DatabaseConnections.IsConfigured(configuration))
        {
            services.AddSingleton<IIdempotencyStore>(provider => new IdempotencyStore(
                provider.GetRequiredService<DatabaseConnections>().App,
                provider.GetRequiredService<TimeProvider>(),
                TimeSpan.FromHours(
                    provider.GetRequiredService<IOptions<Application.Configuration.Security.IdempotencyOptions>>().Value.ValidityHours)));
            services.AddScheduledJob<IdempotencyCleanupJob>();
            services.TryAddSingleton<BackgroundWakeupBootstrap>();
            if (!environment.IsEnvironment("Testing") && configuration.GetValue<bool>("FileDispatch:Enabled"))
            {
                services.AddHostedService(provider => provider.GetRequiredService<BackgroundWakeupBootstrap>());
            }
        }

        return services;
    }

    private static void AddPrivateStorage(IServiceCollection services)
    {
        services.AddSingleton<IFileStore, Files.LocalFileStore>();
        services.AddSingleton<IFileStoreMaintenance>(provider => (Files.LocalFileStore)provider.GetRequiredService<IFileStore>());
        services.AddSingleton<IFileContentInspector, Files.FileContentInspector>();
        services.AddSingleton<IFileStorageStatus, Files.LocalFileStorageStatus>();
        services.AddScoped<IFileIntake, Files.FileIntake>();
        services.AddSingleton<IFileUploadGrants, Files.LocalFileUploadGrants>();
        services.AddSingleton<IVideoSanitizer>(provider => new Files.LocalVideoSanitizer(
            provider.GetRequiredService<IOptions<Files.LocalFileStoreOptions>>().Value.VideoToolDirectory));
        services.AddScoped<IVideoAssembler, Files.LocalVideoAssembler>();
    }

    private static void AddExternalClients(IServiceCollection services)
    {
        services.AddExternalHttpClient(JiraAccountClient.Name, ExternalHttpProfile.ProviderApi,
            client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) =>
            {
                if (handler is SocketsHttpHandler sockets) sockets.UseCookies = false;
            });
        services.AddScoped<IOpenRouterConnectionProofStore, OpenRouterConnectionProofStore>();
        services.AddOpenRouterAccountClient();
        services.AddExternalHttpClient<IDnsTxtLookup, CloudflareDnsTxtLookup>(
            ExternalHttpProfile.PublicLookup,
            client => client.Timeout = TimeSpan.FromSeconds(15));
    }

    private static void AddCapabilityScopes(IServiceCollection services)
    {
        // ADR 0074. Las consultas y los reportes mantienen su conexión de solo lectura.
        services.AddScoped<Application.Interfaces.Integrations.Capabilities.ICapabilityReadOnlyScope, Capabilities.CapabilityReadOnlyScope>();
        services.AddScoped<Application.Interfaces.Integrations.Capabilities.ILinkedAccountScope, Capabilities.LinkedAccountScope>();
    }

    private static void AddLegalDataServices(IServiceCollection services)
    {
        services.AddScoped<IAccountDataExportSource, AccountDataExportSource>();
        services.AddScoped<IAccountDeletionParticipant, LegalAcceptanceDeletionParticipant>();
    }

    // Lo que cada copia retoma al arrancar. Un módulo suma el suyo.
    private static void AddStartupRecovery(IServiceCollection services)
    {
        services.AddScoped<IBackgroundSafetyNetParticipant, DataExportSafetyNetParticipant>();
        services.AddScoped<IBackgroundSafetyNetParticipant, AccountRecoverySafetyNetParticipant>();
        services.AddScoped<IBackgroundSafetyNetParticipant, AccountDeletionSafetyNetParticipant>();
        services.AddScoped<IBackgroundSafetyNetParticipant, InvitationExpirySafetyNetParticipant>();
        services.AddScoped<IBackgroundSafetyNetParticipant, Files.StoredFileSafetyNetParticipant>();
        services.AddScoped<StartupRecoveryCoordinator>();
    }

    // Los trabajos programados del núcleo que borran o vencen datos (cada uno corre una vez entre copias).
    private static void AddCoreScheduledJobs(IServiceCollection services)
    {
        services.AddScheduledJob<IdentityRetentionJob>();
        services.AddScheduledJob<InvitationRetentionJob>();
        services.AddScheduledJob<NotificationReadCleanupJob>();
        services.AddScheduledJob<RateLimitCounterCleanupJob>();
        services.AddScheduledJob<Files.StoredFileSafetyNetJob>();
    }

    /// <summary>
    /// Registra con <c>TryAdd</c> las versiones apagadas de los puertos neutrales de datos estructurados (E12, E14 y E15, §7); cada módulo
    /// opcional reemplaza después los suyos.
    /// </summary>
    public static IServiceCollection AddStructuredData(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredInboxAccess,
            StructuredData.DisabledStructuredInboxAccess>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredContactSource,
            StructuredData.DisabledStructuredContactSource>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredFormSource,
            StructuredData.DisabledStructuredFormSource>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredFormChannel,
            StructuredData.DisabledStructuredFormChannel>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredRecordSink,
            StructuredData.DisabledStructuredRecordSink>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredRecordActionChannel,
            StructuredData.DisabledStructuredRecordActionChannel>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredRecordSource,
            StructuredData.DisabledStructuredRecordSource>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredRecordOriginSource,
            StructuredData.DisabledStructuredRecordOriginSource>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredRuleDrafter,
            StructuredData.DisabledStructuredRuleDrafter>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IAssistantProposalLookup,
            StructuredData.DisabledAssistantProposalLookup>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredChannelAuthoringImportLookup,
            StructuredData.DisabledStructuredChannelAuthoringImportLookup>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredAuthoring,
            StructuredData.DisabledStructuredAuthoring>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredAuthoringCreator,
            StructuredData.DisabledStructuredAuthoringCreator>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredMissingFormSink,
            StructuredData.DisabledStructuredMissingFormSink>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredDocumentSink,
            StructuredData.DisabledStructuredDocumentSink>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredDocumentConversation,
            StructuredData.DisabledStructuredDocumentConversation>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredDocumentChoiceSink,
            StructuredData.DisabledStructuredDocumentConversation>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredDocumentReader,
            StructuredData.DisabledStructuredDocumentReader>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredDocumentAuthor,
            StructuredData.DisabledStructuredDocumentAuthor>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredDocumentOriginGuard,
            StructuredData.DisabledStructuredDocumentOriginGuard>();
        services.TryAddScoped<Application.Interfaces.Integrations.StructuredData.IStructuredInboxAccess,
            StructuredData.DisabledStructuredInboxAccess>();

        return services;
    }

    /// <summary>Versiones apagadas de los puertos neutrales usados en un turno de canal y de la ayuda.</summary>
    public static IServiceCollection AddConversationPorts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IConversationAgent, DisabledConversationAgent>();
        services.TryAddScoped<IConversationAuthoringAgent, DisabledConversationAuthoringAgent>();
        services.TryAddScoped<IConversationAgentReader, DisabledConversationAgent>();
        services.TryAddScoped<IConversationAgentSettings, DisabledConversationAgent>();
        services.TryAddScoped<ISpeechTranscriber, DisabledSpeechTranscriber>();
        services.TryAddScoped<IHelpArticleReader, DisabledHelpArticleReader>();
        return services;
    }
}
