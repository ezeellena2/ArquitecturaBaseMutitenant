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
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.Extensions.Options;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

public static class AssistantModule
{
    /// <summary>La cola dedicada de los turnos (KAN-426): la escucha el oyente y la mira el rescate antes de reencolar.</summary>
    internal const string TurnQueue = "assistant";

    public static IServiceCollection AddAssistantModule(this IServiceCollection services)
    {
        services.AddSingleton<IPersistenceModelContributor, AssistantModelContributor>();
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
        services.AddScoped<IAssistantBudgetAlertRepository, AssistantBudgetAlertRepository>();
        services.AddScheduledJob<AssistantBudgetAlertJob>();
        services.AddScoped<IAssistantBudgetEmailRenderer, Email.AssistantBudgetEmailRenderer>();
        services.AddScoped<IAssistantFinanceReader, AssistantFinanceReader>();
        services.AddScoped<IAssistantUsageReader, AssistantUsageReader>();
        services.AddSingleton<IAssistantProviderCatalog, AssistantProviderCatalog>();
        services.AddScoped<AssistantKeyProtector>();
        services.AddScoped<IAssistantKeyProtector>(provider => provider.GetRequiredService<AssistantKeyProtector>());
        // 0064 §11: el anillo y su control; una copia que no coincide no queda lista («ai-keyring») ni toma turnos, y con
        // IKeyRingReadiness tampoco toma nada de la cola de salida ni de las de los canales.
        services.AddScoped<IAiKeyRingControlRepository, AiKeyRingControlRepository>();
        services.AddScoped<IAiKeyRingControl, HmacAiKeyRingControl>();
        services.AddSingleton<AiKeyRingReadiness>();
        services.AddSingleton<IKeyRingReadiness>(provider => provider.GetRequiredService<AiKeyRingReadiness>());
        services.AddHealthChecks().AddCheck<AiKeyRingHealthCheck>(AiKeyRingHealthCheck.Name);
        // E9 + ADR 0077 §4: transporte nombrado de Anthropic sin reintentos globales, sin redirecciones ni loggers HTTP.
        // 0064 §7 (B13): 10 s para conectarse; vencidos, no se mandó nada y la falla es no disponible.
        services.AddExternalHttpClient(
                AnthropicChatClientBuilder.TransportName,
                ExternalHttpProfile.ProviderApi,
                connectTimeout: AssistantProviderConnectHandler.ConnectTimeout)
            .AddHttpMessageHandler(() => new AssistantProviderConnectHandler());
        services.AddScoped<AnthropicChatClientBuilder>();
        services.AddScoped<IChatClientFactory, AnthropicChatClientFactory>();
        services.AddOptions<AssistantSpeechOptions>().BindConfiguration(AssistantSpeechOptions.SectionName);
        services.AddExternalHttpClient(OpenAiSpeechClient.TransportName, ExternalHttpProfile.ProviderApi,
                connectTimeout: AssistantProviderConnectHandler.ConnectTimeout)
            .AddHttpMessageHandler(() => new AssistantProviderConnectHandler());
        services.AddScoped<IAssistantSpeechClient, OpenAiSpeechClient>();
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

    /// <summary>Un solo lector de la configuración de Plataforma, visto por cada puerto que la lee.</summary>
    private static void AddSettingsReaders(IServiceCollection services)
    {
        services.AddScoped<AssistantSettingsReader>();
        services.AddScoped<IAssistantSettingsReader>(provider => provider.GetRequiredService<AssistantSettingsReader>());
        services.AddScoped<IAssistantAgentLimitsReader>(provider => provider.GetRequiredService<AssistantSettingsReader>());
        services.AddScoped<IAssistantTurnPlacesReader>(provider => provider.GetRequiredService<AssistantSettingsReader>());
    }
}
