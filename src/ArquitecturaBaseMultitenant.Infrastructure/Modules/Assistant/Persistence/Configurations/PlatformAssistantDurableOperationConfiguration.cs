using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class PlatformAssistantDurableOperationConfiguration : IEntityTypeConfiguration<PlatformAssistantDurableOperation>
{
    public void Configure(EntityTypeBuilder<PlatformAssistantDurableOperation> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("PlatformAssistantDurableOperations", Schemas.Platform);
        builder.HasKey(value => value.Id);
        AssistantConversationMapping.ConfigureDurableOperation(builder);
        builder.HasIndex(value => new { value.OwnerUserId, value.Key }).IsUnique();
        builder.HasIndex(value => new { value.OwnerUserId, value.ConversationId, value.Id });
    }
}
