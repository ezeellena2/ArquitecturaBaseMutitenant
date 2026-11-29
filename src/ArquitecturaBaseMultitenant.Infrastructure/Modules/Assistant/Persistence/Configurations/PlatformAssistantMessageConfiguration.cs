using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class PlatformAssistantMessageConfiguration : IEntityTypeConfiguration<PlatformAssistantMessage>
{
    public void Configure(EntityTypeBuilder<PlatformAssistantMessage> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("PlatformAssistantMessages", Schemas.Platform);
        builder.HasKey(value => value.Id);
        builder.HasAlternateKey(value => new { value.ConversationId, value.Id });
        AssistantConversationMapping.ConfigureMessage(builder);
        builder.HasOne<PlatformAssistantConversation>().WithMany().HasForeignKey(value => value.ConversationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(value => new { value.ConversationId, value.CreatedAtUtc, value.Id });
    }
}
