using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

/// <summary>
/// La propuesta de un turno (ADR 0068 §8), privada y con RLS, sin auditoría de entidad porque su contenido es de un chat, como
/// los mensajes. Se borra con su mensaje, que se borra con su conversación.
/// </summary>
internal sealed class AssistantProposalConfiguration : IEntityTypeConfiguration<AssistantProposal>
{
    public void Configure(EntityTypeBuilder<AssistantProposal> builder)
    {
        AssistantConversationMapping.ConfigureMessageItem(builder, "AssistantProposals");
        AssistantConversationMapping.ConfigureProposal(builder);
        builder.Property(value => value.Content).HasColumnType("jsonb");
        builder.ToTable("AssistantProposals", Schemas.Tenant, table => table.HasCheckConstraint("CK_AssistantProposals_KindContent",
            "(\"Kind\" = 'Action' AND \"ActionId\" IS NOT NULL AND \"ActionVersion\" IS NOT NULL AND \"Content\" IS NULL) OR (\"Kind\" IN ('Form', 'Catalog', 'CatalogImport') AND \"ActionId\" IS NULL AND \"ActionVersion\" IS NULL AND jsonb_typeof(\"Content\") = 'object' AND \"Content\" IS NOT NULL)"));
        // Reemplazar dentro de su clase: la propuesta nueva de una conversación.
        builder.HasIndex(value => new { value.TenantId, value.ConversationId, value.Kind }).HasFilter("\"State\" = 'New'");
    }
}
