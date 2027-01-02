using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant;

/// <summary>
/// Registra los servicios del Asistente en un solo lugar: el módulo se quita sacando esta llamada, y el núcleo no nombra ninguno.
/// </summary>
public static class AssistantModule
{
    public static IServiceCollection AddAssistantModule(this IServiceCollection services)
    {
        services.AddScoped<IAssistantConversationService, AssistantConversationService>();
        services.AddScoped<IAssistantAttachmentService, AssistantAttachmentService>();
        services.AddScoped<IAssistantAudioService, AssistantAudioService>();
        services.AddScoped<AssistantAudioPolicy>();
        services.AddScoped<AssistantAudioAccessPolicy>();
        services.AddScoped<AssistantConversationReadPolicy>();
        services.AddScoped<AssistantSpeechModelPolicy>();
        services.AddScoped<AssistantAudioInputResolver>();
        services.AddScoped<AssistantConversationWriteGuard>();
        services.AddScoped<AssistantAudioWriter>();
        services.AddScoped<IFileUseContributor, AssistantAudioUseContributor>();
        services.AddScoped<IDurableIdempotencyContributor, AssistantAudioDurableContributor>();
        services.AddScoped<IAssistantAudioAttemptService, AssistantAudioAttemptService>();
        services.AddScoped<IAssistantAudioTranscriptionService, AssistantAudioTranscriptionService>();
        services.AddScoped<IQueuedMessageConsumer<TranscribeAssistantAudio>>(provider => provider.GetRequiredService<IAssistantAudioTranscriptionService>());
        services.AddScoped<IAssistantUploadAdmission>(provider => (IAssistantUploadAdmission)provider.GetRequiredService<IAssistantAttachmentService>());
        services.AddScoped<AssistantUploadPolicy>();
        services.AddScoped<AssistantAttachmentWriter>();
        services.AddScoped<IAssistantExportService, AssistantExportService>();
        AddProposals(services);
        services.AddScoped<IAssistantReportService, AssistantReportService>();
        services.AddScoped<AssistantProposalBuilder>();
        AddProposalWriters(services);
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IAssistantProposalLookup, AssistantProposalLookup>();
        services.AddScoped<AssistantReportBuilder>();
        services.AddScoped<AssistantReportAvailabilityPolicy>();
        services.AddScoped<AssistantReportTitleBuilder>();
        services.AddScoped<AssistantToolResultWriter>();
        services.AddScoped<AssistantAuthoringTools>();
        services.AddScoped<AssistantTurnAuthoringResolver>();
        services.AddScoped<AssistantAuthoringAdmissionPolicy>();
        services.AddScoped<AssistantHomeAuthoringPolicy>();
        services.AddScoped<AssistantAuthoringUploadPolicy>();
        services.AddScoped<AssistantAuthoringModelPolicy>();
        services.AddScoped<AssistantReportSheetBuilder>();
        AddRetention(services);
        services.AddScoped<IAssistantDurableService, AssistantDurableService>();
        services.AddScoped<IAssistantTurnService, AssistantTurnService>();
        services.AddScoped<IAssistantTurnDiscoveryService, AssistantTurnDiscoveryService>();
        services.AddScoped<IAssistantTurnQueueService, AssistantTurnQueueService>();
        services.AddScoped<IAssistantTurnExecutionService, AssistantTurnExecutionService>();
        services.AddScoped<IQueuedMessageConsumer<ExecuteAssistantTurn>>(provider =>
            provider.GetRequiredService<IAssistantTurnExecutionService>());
        services.AddWorkContributor<AssistantQueuedMessageContributor>();
        AddTurnPieces(services);
        services.AddScoped<ILiveNoticeTopicGuard, AssistantLiveNoticeGuard>();
        services.AddScoped<AssistantTurnWriter>();
        services.AddScoped<AssistantExecutionIdentityResolver>();
        services.AddScoped<AssistantTurnBuilder>();
        services.AddScoped<AssistantProposalHistoryBuilder>();
        services.AddScoped<AssistantTurnToolBuilder>();
        services.AddScoped<AssistantConversationWriter>();
        services.AddScoped<AssistantQuickPreparationBuilder>();
        services.AddScoped<AssistantSnapshotPrivacyGuard>();
        services.AddScoped<AssistantConversationPolicy>();
        services.AddScoped<AssistantStateBuilder>();
        services.AddScoped<AssistantStateConfigurationBuilder>();
        services.AddScoped<IAssistantNoticeService, AssistantNoticeService>();
        services.AddScoped<AssistantNoticePolicy>();
        services.AddScoped<AssistantNoticeWriter>();
        AddSettingsServices(services);
        services.AddScoped<IAssistantAgentService, AssistantAgentService>();
        services.AddScoped<AssistantAgentActionResolver>();
        services.AddScoped<IConversationAgentActionReader>(provider => provider.GetRequiredService<AssistantAgentActionResolver>());
        services.AddScoped<IConversationAgentConfigurationPolicy>(provider => provider.GetRequiredService<AssistantAgentActionResolver>());
        services.AddScoped<IConversationAgent, ConversationAgentService>();
        services.AddScoped<IConversationAuthoringAgent, AssistantChannelAuthoringRequester>();
        services.AddScoped<AssistantChannelAuthoringToolInvoker>();
        services.AddScoped<AssistantChannelContextResolver>();
        services.AddScoped<AssistantChannelModelPolicy>();
        services.AddScoped<AssistantChannelAvailabilityGuard>();
        services.AddScoped<AssistantChannelTurnBuilder>();
        services.AddScoped<AssistantChannelWorkWriter>();
        services.AddScoped<AssistantChannelWorkFinalizer>();
        services.AddScoped<AssistantChannelExecutionRequester>();
        services.AddScoped<IAssistantAgentSimulation, AssistantAgentSimulationRequester>();
        services.AddScoped<AssistantOperatorChannelRequester>();
        services.AddScoped<IStructuredRuleDrafter, AssistantStructuredRuleDrafter>();
        services.AddScoped<AssistantAgentSimulationWriter>();
        services.AddScoped<AssistantAgentSimulationBuilder>();
        services.AddScoped<AssistantChannelLedgerService>();
        services.AddScoped<IAssistantChannelLedgerService>(provider => provider.GetRequiredService<AssistantChannelLedgerService>());
        services.AddScoped<IAssistantChannelWorkLedgerService>(provider => provider.GetRequiredService<AssistantChannelLedgerService>());
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredDocumentReader, AssistantDocumentReader>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData.IStructuredDocumentAuthor, AssistantDocumentAuthor>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech.ISpeechTranscriber, AssistantSpeechTranscriber>();
        services.AddScoped<IAssistantChannelExpiryService>(provider => provider.GetRequiredService<AssistantChannelLedgerService>());
        services.AddScoped<IConversationAgentSettings>(provider => provider.GetRequiredService<IAssistantAgentService>());
        services.AddScoped<IConversationAgentReader>(provider => provider.GetRequiredService<IAssistantAgentService>());
        services.AddScoped<IConversationAgentCreationService, AssistantAgentCreator>();
        services.AddScoped<IAiKeyRingControlService, AiKeyRingControlService>();
        services.AddScoped<IAssistantUsageService, AssistantUsageService>();
        services.AddScoped<AssistantUsagePolicy>();
        services.AddScoped<AssistantUsageBuilder>();
        services.AddScoped<IAssistantModelService, AssistantModelService>();
        services.AddScoped<IAssistantPolicyService, AssistantPolicyService>();
        services.AddScoped<AssistantSessionPolicy>();
        services.AddScoped<AssistantAccessPolicy>();
        // ADR 0074: la persona del chat es quien llama a las capacidades; el invocador es el del núcleo, el mismo que usa el MCP.
        services.Replace(ServiceDescriptor.Scoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities.ICapabilityCaller, AssistantCapabilityCaller>());
        services.AddScoped<AssistantInteractionsBuilder>();
        services.AddScoped<AssistantToolResolver>();
        services.AddScoped<AssistantQuickResponseBuilder>();
        services.AddScoped<IAssistantQuickService, AssistantQuickService>();
        services.AddScoped<Tools.AssistantToolCatalog>();
        AddCapabilities(services);
        // ADR 0068 §6 y §7: el registro de las acciones, sus tres herramientas y la lista de calificadas del módulo.
        services.AddSingleton(_ => Actions.AssistantActionQualifications.Load());
        services.AddScoped<Actions.AssistantActionCatalog>();
        services.AddScoped<Actions.AssistantActionTools>();
        services.AddScoped<AssistantModelWriter>();
        services.AddScoped<AssistantLimitGuard>();
        services.AddScoped<AssistantQuotaDayResolver>();
        services.AddScoped<AssistantRequestTimeBuilder>();
        services.AddScoped<AssistantUsageWriter>();
        AddBudgetAlerts(services);
        services.AddScoped<IAssistantUsageFinalizer>(provider => provider.GetRequiredService<AssistantUsageWriter>());
        services.AddScoped<IAssistantConfigurationPolicy, AssistantConfigurationPolicy>();
        services.AddScoped<AssistantConnectionPolicy>();
        services.AddOptions<AssistantOptions>().BindConfiguration(AssistantOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IFeatureDefinitionContributor, AssistantFeatureDefinitionContributor>();
        services.AddScoped<IModuleLimitContributor, AssistantModuleLimitContributor>();
        services.AddScoped<IFeatureAvailabilityPolicy, AssistantAvailabilityPolicy>();
        services.AddScoped<IModuleCapabilityContributor, AssistantCapabilityContributor>();
        services.AddSingleton<IErrorTextSource, AssistantErrorTextSource>();
        return services;
    }

    private static void AddCapabilities(IServiceCollection services)
    {
        // El invocador también usa la política de acceso. Se resuelve recién al revalidar una consulta terminada.
        services.AddScoped<Func<CapabilityInvoker>>(provider => provider.GetRequiredService<CapabilityInvoker>);
        services.AddScoped<AssistantReadScopeGuard>();
        services.AddScoped<AssistantHelpAvailabilityPolicy>();
        services.AddScoped<IReadCapabilitySource, Capabilities.HelpArticleReadSource>();
        AddCapabilityCatalog(services);
        services.AddScoped<IReadCapabilitySource, Capabilities.AssistantInteractionReadSource>();
        services.AddScoped<IReadCapabilitySource, Capabilities.AssistantUsageReadSource>();
        services.AddScoped<IAssistantScreenSource, Capabilities.AssistantScreenSource>();
        services.AddScoped<Capabilities.AssistantScreenCatalog>();
        services.AddScoped<AssistantScreenContextPolicy>();
        services.AddScoped<AssistantScreenContextResolver>();
    }

    private static void AddSettingsServices(IServiceCollection services)
    {
        services.AddScoped<IAssistantSettingsService, AssistantSettingsService>();
        services.AddScoped<IAssistantOperationsService, AssistantOperationsService>();
        services.AddScoped<AssistantOperationsWriter>();
        services.AddScoped<AssistantRuntimePolicy>();
        services.AddScoped<IEmployeeAssistantAccess, EmployeeAssistantAccessPolicy>();
        services.AddScoped<IEmployeeAssistantConsent, EmployeeAssistantConsentPolicy>();
        services.AddScoped<AssistantSettingsBuilder>();
        services.AddScoped<AssistantSettingsSelectionPolicy>();
        services.AddScoped<AssistantSettingsWriter>();
        services.AddScoped<AssistantSettingsAuditWriter>();
    }

    // Lo que el Asistente borra: por antigüedad, por el pedido de una persona y los archivos que se soltaron.
    private static void AddRetention(IServiceCollection services)
    {
        services.AddScoped<IAccountDeletionParticipant, AssistantAccountDeletionParticipant>();
        services.AddScoped<IMembershipEndParticipant, AssistantMembershipEndParticipant>();
        services.AddScoped<IAssistantRetentionService, AssistantRetentionService>();
        services.AddScoped<IQueuedMessageConsumer<DeleteReleasedAssistantFiles>>(provider => provider.GetRequiredService<IAssistantRetentionService>());
        services.AddScoped<AssistantConversationResolver>();
        services.AddScoped<AssistantConversationRemover>();
        services.AddScoped<AssistantFileReleaseIssuer>();
        services.AddScoped<AssistantRetentionWriter>();
        services.AddScoped<AssistantAudioCleanupWriter>();
        services.AddScoped<IAssistantSnapshotRetentionService, AssistantSnapshotRetentionService>();
        services.AddScoped<AssistantSnapshotRetentionWriter>();
    }

    /// <summary>Las piezas que preparan, admiten y avisan cada turno del Inicio (KAN-708: sus lugares).</summary>
    private static void AddTurnPieces(IServiceCollection services)
    {
        services.AddScoped<AssistantTurnPreparationBuilder>();
        services.AddScoped<AssistantTurnRequester>();
        services.AddScoped<AssistantTurnAdmissionGuard>();
        services.AddScoped<AssistantTurnSignalIssuer>();
        services.AddScoped<AssistantTurnQueueGuard>();
        services.AddScoped<AssistantPersonChannelGuard>();
        services.AddScoped<AssistantChannelReadsBuilder>();
        services.AddScoped<AssistantPersonReplyBuilder>();
        services.AddScoped<IAssistantPersonTurnService, AssistantPersonTurnService>();
        services.AddScoped<Interfaces.Integrations.ILinkedPersonTurnSource, LinkedPersonTurnRequester>();
        services.AddScoped<ILinkedPersonAssistant, LinkedPersonAssistantRequester>();
        services.AddScoped<ILinkedPersonClassifier, AssistantPersonIntentRequester>();
    }

    private static void AddProposalWriters(IServiceCollection services)
    {
        services.AddScoped<AssistantProposalWriter>();
        services.AddScoped<AssistantProposalConfirmationWriter>();
    }

    private static void AddCapabilityCatalog(IServiceCollection services)
    {
        services.AddScoped<AssistantCatalogActionPolicy>();
        services.AddScoped<AssistantCapabilityCatalogBuilder>();
        services.AddScoped<IAssistantCapabilityCatalogService, AssistantCapabilityCatalogService>();
        // El catálogo enumera las fuentes, incluida esta. Recién se lo necesita al ejecutar la consulta.
        services.AddScoped<Func<IAssistantCapabilityCatalogService>>(provider => provider.GetRequiredService<IAssistantCapabilityCatalogService>);
        services.AddScoped<IReadCapabilitySource, Capabilities.AssistantCatalogReadSource>();
    }

    private static void AddBudgetAlerts(IServiceCollection services)
    {
        services.AddScoped<AssistantBudgetAlertNoticeBuilder>();
        services.AddScoped<AssistantBudgetNotifier>();
        services.AddScoped<IAssistantBudgetAlertService, AssistantBudgetAlertService>();
        services.AddScoped<IQueuedMessageConsumer<RecheckAssistantBudgetAlerts>>(provider => provider.GetRequiredService<IAssistantBudgetAlertService>());
        services.AddScoped<AssistantBudgetRecipientObserver>();
        services.AddScoped<INoticeRecipientObserver>(provider => provider.GetRequiredService<AssistantBudgetRecipientObserver>());
        services.AddScoped<IModuleActivationObserver>(provider => provider.GetRequiredService<AssistantBudgetRecipientObserver>());
        services.AddScoped<AssistantBudgetDeliveryPolicy>();
        services.AddScoped<IEmailDispatchPolicy>(provider => provider.GetRequiredService<AssistantBudgetDeliveryPolicy>());
        services.AddScoped<IOutboxDeliveryObserver>(provider => provider.GetRequiredService<AssistantBudgetDeliveryPolicy>());
        services.AddScoped<IOutboxRetentionParticipant>(provider => provider.GetRequiredService<AssistantBudgetDeliveryPolicy>());
    }

    /// <summary>Las propuestas: las rutas de la pantalla y la confirmación desde un canal vinculado.</summary>
    private static void AddProposals(IServiceCollection services)
    {
        services.AddScoped<IAssistantProposalService, AssistantProposalService>();
        services.AddScoped<LinkedPersonActionResultBuilder>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations.ILinkedPersonActions,
            LinkedPersonActionRequester>();
    }
}
