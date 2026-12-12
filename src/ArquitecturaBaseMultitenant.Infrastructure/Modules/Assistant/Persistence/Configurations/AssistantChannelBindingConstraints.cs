namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal static class AssistantChannelBindingConstraints
{
    internal static string For(string ownerColumn) => $$""" ("{{ownerColumn}}" IS NOT NULL AND "ChannelId" IS NULL AND "ChannelConversationId" IS NULL) OR ("{{ownerColumn}}" IS NULL AND "ChannelId" IS NOT NULL AND "ChannelConversationId" IS NOT NULL AND "ScopeTenantId" IS NOT NULL AND "Access" = 'Business') """;
}
