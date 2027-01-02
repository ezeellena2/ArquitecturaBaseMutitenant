using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Infrastructure.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Speech;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.Extensions.Options;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>Conecta el almacenamiento, los proveedores y los trabajos del Asistente con el núcleo.</summary>
public static class AssistantModule
{
    /// <summary>La cola dedicada de los turnos (KAN-426): la escucha el oyente y la mira el rescate antes de reencolar.</summary>
    internal const string TurnQueue = "assistant";

    /// <summary>
    /// El tope del transporte queda por encima de lo que se elige en Funcionamiento: con los 100 s de .NET, una espera mayor
    /// se cortaba antes. Cada llamada corta con la espera del proveedor; la transcripción, con el plazo de su turno.
    /// </summary>
    internal static readonly TimeSpan ProviderCeiling = TimeSpan.FromSeconds(AssistantOperationPolicy.MaxProviderTimeoutSeconds + 10);
    internal static readonly TimeSpan SpeechCeiling = TimeSpan.FromSeconds(AssistantOperationPolicy.MaxTurnTimeoutSeconds + 10);

    public static IServiceCollection AddAssistantModule(this IServiceCollection services)
    {
        AddModelAndDataExport(services);
        AddSettingsReaders(services);
        services.AddScoped<IAssistantTurnRepository, AssistantTurnRepository>();
        services.AddScoped<AssistantTurnStore, TenantAssistantTurnStore>();
        services.AddScoped<AssistantTurnStore, PlatformAssistantTurnStore>();
        services.AddScoped<IAssistantChatContext, AssistantChatContext>();
        services.AddQueuedMessageListener(
            TurnQueue,
            AssistantTechnicalLimits.TurnsPerCopy,
            static provider => provider.GetRequiredService<IOptions<AssistantOptions>>().Value.TurnWorkerEnabled);
        services.AddSingleton<IAssistantTurnNotifier>(provider => new RedisAssistantTurnNotifier(
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<RedisAssistantTurnNotifier>>(),
            provider.GetService<Caching.RedisConnection>()));
        services.AddSingleton<AssistantTurnRunner>();
        services.AddSingleton<IAssistantTurnRunner>(provider => provider.GetRequiredService<AssistantTurnRunner>());
        services.AddScoped<IBackgroundSafetyNetParticipant, AssistantTurnSafetyNetParticipant>();
        services.AddScoped<IAssistantConversationReader, AssistantConversationReader>();
        services.AddScoped<IAssistantNoticeReader, AssistantNoticeReader>();
        services.AddScoped<IAssistantNoticeRepository, AssistantNoticeRepository>();
        services.AddScoped<IModuleDataSeedContributor, AssistantLegalDocumentSeed>();
        services.AddScoped<IAssistantConversationRepository, AssistantConversationRepository>();
        services.AddScoped<IAssistantDurableRepository, AssistantDurableRepository>();
        services.AddScoped<IAssistantSnapshotRetentionRepository, AssistantSnapshotRetentionRepository>();
        services.AddScheduledJob<Retention.AssistantSnapshotRetentionJob>();
        services.AddScoped<IAssistantAccountDeletionCleanupRepository, AssistantAccountDeletionCleanupRepository>();
        services.AddScoped<IPlatformAssistantConversationRepository, PlatformAssistantConversationRepository>();
        services.AddScoped<IAssistantSettingsRepository, AssistantSettingsRepository>();
        services.AddScoped<AssistantAgentRepository>();
        services.AddScoped<IAssistantAgentRepository>(provider => provider.GetRequiredService<AssistantAgentRepository>());
        services.AddScoped<IAssistantAgentSnapshotReader>(provider => provider.GetRequiredService<AssistantAgentRepository>());
        services.AddScoped<IAssistantChannelWorkRepository, AssistantChannelWorkRepository>();
        services.AddScoped<IAssistantDocumentWorkResultRepository, AssistantDocumentWorkResultRepository>();
        services.AddScoped<IAssistantChannelProvider, AnthropicAssistantChannelProvider>();
        services.AddScoped<IAssistantChannelAuthoringProvider, AnthropicAssistantChannelProvider>();
        services.AddScoped<IChannelCapabilityReadOnlyScope, CapabilityReadOnlyScope>();
        services.AddScoped<ILinkedChannelCapabilityReadOnlyScope, CapabilityReadOnlyScope>();
        services.AddScoped<IAssistantModelRepository, AssistantModelRepository>();
        services.AddScoped<IAssistantModelReader, AssistantModelReader>();
        services.AddScoped<IAssistantFinanceRepository, AssistantFinanceRepository>();
        AddBudgetNotices(services);
        services.AddScoped<IAssistantFinanceReader, AssistantFinanceReader>();
        services.AddScoped<IAssistantUsageReader, AssistantUsageReader>();
        services.AddSingleton<IAssistantProviderCatalog, AssistantProviderCatalog>();
        AddProviderKeys(services);
        // 0064 §11: el anillo y su control; una copia que no coincide no queda lista («ai-keyring») ni toma turnos, y con
        // IKeyRingReadiness tampoco toma nada de la cola de salida ni de las de los canales.
        services.AddScoped<IAiKeyRingControlRepository, AiKeyRingControlRepository>();
        services.AddScoped<IAiKeyRingControl, HmacAiKeyRingControl>();
        services.AddSingleton<AiKeyRingReadiness>();
        services.AddSingleton<IKeyRingReadiness>(provider => provider.GetRequiredService<AiKeyRingReadiness>());
        services.AddHealthChecks().AddCheck<AiKeyRingHealthCheck>(AiKeyRingHealthCheck.Name);
        AddProviderTransports(services);
        services.AddScoped<IModuleDataSeedContributor, AssistantSpeechModelSeed>();
        services.AddScoped<IAssistantAttachmentRepository, AssistantAttachmentRepository>();
        services.AddScoped<IAssistantAudioRepository, AssistantAudioRepository>();
        services.AddScoped<IAssistantAttachmentContentReader, AssistantAttachmentContentReader>();
        services.AddScoped<IAssistantExportRenderer, Export.AssistantExportRenderer>();
        services.AddScoped<IAssistantRetentionRepository, AssistantRetentionRepository>();
        services.AddScoped<IAssistantProposalRepository, AssistantProposalRepository>();
        services.AddScoped<IAssistantReportRepository, AssistantReportRepository>();
        services.AddScoped<IAssistantReportSpreadsheet, AssistantReportSpreadsheet>();
        services.AddScheduledJob<Retention.AssistantRetentionJob>();
        services.AddSingleton<IValidateOptions<AssistantOptions>, AssistantOptionsValidator>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help.IHelpArticleReader,
            Help.RepositoryHelpArticleReader>();
        services.AddScoped<IModuleDataSeedContributor, AssistantReferenceDataSeed>();
        return services;
    }

    private static void AddModelAndDataExport(IServiceCollection services)
    {
        services.AddSingleton<IPersistenceModelContributor, AssistantModelContributor>();
        services.AddScoped<IAccountDataExportSource, AssistantDataExportSource>();
    }

    private static void AddBudgetNotices(IServiceCollection services)
    {
        services.AddScoped<IAssistantBudgetAlertRepository, AssistantBudgetAlertRepository>();
        services.AddScoped<IWorkBacklogReader, AssistantBudgetBacklogReader>();
        services.AddScoped<IStuckWorkCaseReader, AssistantBudgetCaseReader>();
        services.AddScoped<IAssistantBudgetEmailRenderer, Email.AssistantBudgetEmailRenderer>();
        services.AddScoped<IBackgroundSafetyNetParticipant, AssistantBudgetSafetyNetParticipant>();
    }

    private static void AddProviderTransports(IServiceCollection services)
    {
        // E9 + ADR 0077 §4: transporte nombrado de Anthropic sin reintentos globales, sin redirecciones ni loggers HTTP.
        // 0064 §7 (B13): 10 s para conectarse; vencidos, no se mandó nada y la falla es no disponible.
        services.AddExternalHttpClient(
                AnthropicChatClientBuilder.TransportName,
                ExternalHttpProfile.ProviderApi,
                client => client.Timeout = ProviderCeiling,
                connectTimeout: AssistantProviderConnectHandler.ConnectTimeout)
            .AddHttpMessageHandler(() => new AssistantProviderConnectHandler());
        services.AddScoped<AnthropicChatClientBuilder>();
        services.AddScoped<IChatClientFactory, AnthropicChatClientFactory>();
        services.AddOptions<AssistantSpeechOptions>().BindConfiguration(AssistantSpeechOptions.SectionName);
        services.AddExternalHttpClient(OpenAiSpeechClient.TransportName, ExternalHttpProfile.ProviderApi,
                client => client.Timeout = SpeechCeiling,
                connectTimeout: AssistantProviderConnectHandler.ConnectTimeout)
            .AddHttpMessageHandler(() => new AssistantProviderConnectHandler());
        services.AddScoped<IAssistantSpeechClient, OpenAiSpeechClient>();
    }

    /// <summary>Un solo lector de la configuración de Plataforma, visto por cada puerto que la lee.</summary>
    private static void AddSettingsReaders(IServiceCollection services)
    {
        services.AddScoped<IAssistantOperationsReader, AssistantOperationsReader>();
        services.AddScoped<AssistantSettingsReader>();
        services.AddScoped<IAssistantSettingsReader>(provider => provider.GetRequiredService<AssistantSettingsReader>());
        services.AddScoped<IAssistantAgentLimitsReader>(provider => provider.GetRequiredService<AssistantSettingsReader>());
        services.AddScoped<IAssistantTurnPlacesReader>(provider => provider.GetRequiredService<AssistantSettingsReader>());
    }

    private static void AddProviderKeys(IServiceCollection services)
    {
        services.AddScoped<AssistantKeyProtector>();
        services.AddScoped<IAssistantKeyProtector>(provider => provider.GetRequiredService<AssistantKeyProtector>());
        services.AddScoped<IAssistantSpeechKeyProtector>(provider => provider.GetRequiredService<AssistantKeyProtector>());
    }
}
