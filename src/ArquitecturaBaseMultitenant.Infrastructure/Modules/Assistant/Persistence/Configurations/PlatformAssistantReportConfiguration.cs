using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

/// <summary>El reporte que le armó el Asistente a un operador: como el de una organización, sin su columna. Se borra con su mensaje.</summary>
internal sealed class PlatformAssistantReportConfiguration : IEntityTypeConfiguration<PlatformAssistantReport>
{
    public void Configure(EntityTypeBuilder<PlatformAssistantReport> builder)
    {
        AssistantConversationMapping.ConfigurePlatformMessageItem(builder, "PlatformAssistantReports",
            value => new { value.ConversationId, value.MessageId });
        AssistantConversationMapping.ConfigureReport(builder);
    }
}
