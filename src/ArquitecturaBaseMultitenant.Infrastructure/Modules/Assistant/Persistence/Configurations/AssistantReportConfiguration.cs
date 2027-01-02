using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

/// <summary>
/// El reporte de un turno (ADR 0074, pilar 2), privado y con RLS, sin auditoría de entidad porque es parte de un chat, como las
/// propuestas. Guarda la consulta, nunca filas ni nombres. Se borra con su mensaje, que se borra con su conversación.
/// </summary>
internal sealed class AssistantReportConfiguration : IEntityTypeConfiguration<AssistantReport>
{
    public void Configure(EntityTypeBuilder<AssistantReport> builder)
    {
        AssistantConversationMapping.ConfigureMessageItem(builder, "AssistantReports");
        AssistantConversationMapping.ConfigureReport(builder);
    }
}
