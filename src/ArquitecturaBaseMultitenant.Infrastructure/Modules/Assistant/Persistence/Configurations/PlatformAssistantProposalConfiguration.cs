using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

/// <summary>
/// El cambio que el Asistente le preparó a un operador: como el de una organización, sin columna de organización y sin borradores,
/// porque en Plataforma solo hay acciones. Se borra con su mensaje.
/// </summary>
internal sealed class PlatformAssistantProposalConfiguration : IEntityTypeConfiguration<PlatformAssistantProposal>
{
    public void Configure(EntityTypeBuilder<PlatformAssistantProposal> builder)
    {
        AssistantConversationMapping.ConfigurePlatformMessageItem(builder, "PlatformAssistantProposals",
            value => new { value.ConversationId, value.MessageId });
        AssistantConversationMapping.ConfigureProposal(builder);
        builder.Ignore(value => value.Content);
        builder.ToTable("PlatformAssistantProposals", Schemas.Platform, table => table.HasCheckConstraint("CK_PlatformAssistantProposals_Kind",
            "\"Kind\" = 'Action' AND \"ActionId\" IS NOT NULL AND \"ActionVersion\" IS NOT NULL"));
        builder.HasIndex(value => new { value.ConversationId, value.Kind }).HasFilter("\"State\" = 'New'");
    }
}
