using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;

internal sealed class AssistantModelContributor : IPersistenceModelContributor
{
    public string ConfigurationNamespace => typeof(Configurations.AssistantConversationConfiguration).Namespace!;
    public IReadOnlyDictionary<Type, string> GlobalEntities { get; } = new Dictionary<Type, string>
    {
        [typeof(PlatformAssistantConversation)] = Schemas.Platform,
        [typeof(PlatformAssistantConversationActivity)] = Schemas.Platform,
        [typeof(PlatformAssistantDurableOperation)] = Schemas.Platform,
        [typeof(AssistantTurnWork)] = Schemas.Platform,
        [typeof(AssistantSnapshotRetentionIndex)] = Schemas.Platform,
        [typeof(PlatformAssistantFileCleanup)] = Schemas.Platform,
        [typeof(PlatformAssistantMessage)] = Schemas.Platform,
        [typeof(PlatformAssistantAttachment)] = Schemas.Platform,
        [typeof(PlatformAssistantTurn)] = Schemas.Platform,
        [typeof(PlatformAssistantProposal)] = Schemas.Platform,
        [typeof(PlatformAssistantReport)] = Schemas.Platform,
        [typeof(PlatformAssistantUsageDaily)] = Schemas.Platform,
        [typeof(AssistantPlatformSettings)] = Schemas.Platform,
        [typeof(AssistantPlatformProviderIssue)] = Schemas.Platform,
        [typeof(AssistantOrganizationPolicy)] = Schemas.Platform,
        [typeof(AssistantModelPrice)] = Schemas.Platform,
        [typeof(AssistantNoticeAcceptance)] = Schemas.Platform,
        [typeof(AssistantPlatformKeyDailyQuota)] = Schemas.Platform,
        [typeof(AssistantFinancialOperation)] = Schemas.Platform,
        [typeof(AssistantFinancialCall)] = Schemas.Platform,
        [typeof(AssistantBudgetMonth)] = Schemas.Platform,
        [typeof(AssistantBudgetDelivery)] = Schemas.Platform,
        [typeof(AssistantBudgetAlert)] = Schemas.Platform,
        [typeof(AiKeyRingControl)] = Schemas.Platform,
    };
    public void Configure(ModelBuilder builder)
    {
        // Es un valor inmutable convertido a JSON, no una entidad ni una tabla del módulo.
        builder.Ignore<AssistantOperationPolicy>();
        builder.ApplyConfigurationsFromAssembly(GetType().Assembly, type => type.Namespace == ConfigurationNamespace);
    }
}
