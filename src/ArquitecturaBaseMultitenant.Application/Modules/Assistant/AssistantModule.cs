using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant;

public static class AssistantModule
{
    public static IServiceCollection AddAssistantModule(this IServiceCollection services)
    {
        services.AddScoped<IAssistantConversationService, AssistantConversationService>();
        services.AddScoped<IAssistantAttachmentService, AssistantAttachmentService>();
        services.AddScoped<IAssistantUploadAdmission>(provider => (IAssistantUploadAdmission)provider.GetRequiredService<IAssistantAttachmentService>());
        services.AddScoped<AssistantUploadPolicy>();
        services.AddScoped<AssistantAttachmentWriter>();
        services.AddScoped<IAssistantExportService, AssistantExportService>();
        services.AddScoped<IAssistantProposalService, AssistantProposalService>();
        services.AddScoped<IAssistantReportService, AssistantReportService>();
        services.AddScoped<AssistantProposalBuilder>();
        services.AddScoped<AssistantProposalWriter>();
        services.AddScoped<AssistantReportBuilder>();
        services.AddScoped<AssistantReportAvailabilityPolicy>();
        services.AddScoped<AssistantReportTitleBuilder>();
        services.AddScoped<AssistantToolResultWriter>();
        services.AddScoped<AssistantReportSheetBuilder>();
        services.AddScoped<IAssistantRetentionService, AssistantRetentionService>();
        services.AddScoped<AssistantRetentionWriter>();
        services.AddScoped<IAssistantDurableService, AssistantDurableService>();
        services.AddScoped<IAssistantSnapshotRetentionService, AssistantSnapshotRetentionService>();
        services.AddScoped<AssistantSnapshotRetentionWriter>();
        services.AddScoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal.IAccountDeletionParticipant, AssistantAccountDeletionParticipant>();
        services.AddScoped<IAssistantTurnService, AssistantTurnService>();
        services.AddScoped<IAssistantTurnDiscoveryService, AssistantTurnDiscoveryService>();
        services.AddScoped<IAssistantTurnExecutionService, AssistantTurnExecutionService>();
        services.AddScoped<IQueuedMessageConsumer<ExecuteAssistantTurn>>(provider =>
            provider.GetRequiredService<IAssistantTurnExecutionService>());
        services.AddSingleton<IQueuedMessageContributor, AssistantQueuedMessageContributor>();
        services.AddScoped<AssistantTurnPreparationBuilder>();
        services.AddScoped<AssistantTurnRequester>();
        services.AddScoped<AssistantTurnAdmissionGuard>();
        services.AddScoped<AssistantTurnSignalIssuer>();
        services.AddScoped<ILiveNoticeTopicGuard, AssistantLiveNoticeGuard>();
        services.AddScoped<AssistantTurnWriter>();
        services.AddScoped<AssistantExecutionIdentityResolver>();
        services.AddScoped<AssistantTurnBuilder>();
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
        services.AddScoped<IAssistantSettingsService, AssistantSettingsService>();
        services.AddScoped<AssistantAgentService>();
        services.AddScoped<IConversationAgentSettings>(provider => provider.GetRequiredService<AssistantAgentService>());
        services.AddScoped<IConversationAgentReader>(provider => provider.GetRequiredService<AssistantAgentService>());
        services.AddScoped<IAiKeyRingControlService, AiKeyRingControlService>();
        services.AddScoped<IAssistantUsageService, AssistantUsageService>();
        services.AddScoped<AssistantUsagePolicy>();
        services.AddScoped<AssistantUsageBuilder>();
        services.AddScoped<IAssistantModelService, AssistantModelService>();
        services.AddScoped<IAssistantPolicyService, AssistantPolicyService>();
        services.AddScoped<AssistantSettingsBuilder>();
        services.AddScoped<AssistantSessionPolicy>();
        services.AddScoped<AssistantAccessPolicy>();
        // ADR 0074: la persona del chat es quien llama a las capacidades; el invocador es el del núcleo, el mismo que usa el MCP.
        services.Replace(ServiceDescriptor.Scoped<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities.ICapabilityCaller, AssistantCapabilityCaller>());
        services.AddScoped<AssistantHelpAvailabilityPolicy>();
        services.AddScoped<AssistantInteractionsBuilder>();
        services.AddScoped<AssistantToolResolver>();
        services.AddScoped<AssistantQuickResponseBuilder>();
        services.AddScoped<IAssistantQuickService, AssistantQuickService>();
        services.AddScoped<Tools.AssistantToolCatalog>();
        services.AddScoped<Tools.AssistantToolDataBuilder>();
        services.AddScoped<IReadCapabilitySource, Capabilities.HelpArticleReadSource>();
        services.AddScoped<IReadCapabilitySource, Capabilities.AssistantInteractionReadSource>();
        services.AddScoped<IReadCapabilitySource, Capabilities.AssistantUsageReadSource>();
        // ADR 0068 §6 y §7: el registro de las acciones, sus tres herramientas y la lista de calificadas del módulo.
        services.AddSingleton(_ => Actions.AssistantActionQualifications.Load());
        services.AddScoped<Actions.AssistantActionCatalog>();
        services.AddScoped<Actions.AssistantActionTools>();
        services.AddScoped<AssistantSettingsSelectionPolicy>();
        services.AddScoped<AssistantSettingsWriter>();
        services.AddScoped<AssistantSettingsAuditWriter>();
        services.AddScoped<AssistantModelWriter>();
        services.AddScoped<AssistantLimitGuard>();
        services.AddScoped<AssistantQuotaDayResolver>();
        services.AddScoped<AssistantRequestTimeBuilder>();
        services.AddScoped<AssistantUsageWriter>();
        services.AddScoped<AssistantBudgetAlertNoticeBuilder>();
        services.AddScoped<AssistantBudgetNotifier>();
        services.AddScoped<IAssistantBudgetAlertService, AssistantBudgetAlertService>();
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
}
