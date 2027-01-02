using UniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence.UniqueKeys;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class AssistantTurnConfiguration : IEntityTypeConfiguration<AssistantTurn>
{
    public void Configure(EntityTypeBuilder<AssistantTurn> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("AssistantTurns", Schemas.Tenant);
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(value => value.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.HasOne<AssistantConversation>().WithMany().HasForeignKey(value => new { value.TenantId, value.ConversationId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(value => new { value.TenantId, value.ConversationId, value.CreatedAtUtc, value.Id });
        builder.HasIndex(value => new { value.TenantId, value.ConversationId }).IsUnique().HasDatabaseName(UniqueKeys.AssistantActiveTurn).HasFilter("\"Status\" = 'Pending' OR \"Status\" = 'Running'");
        builder.Property(value => value.EventsJson).HasColumnType("jsonb");
        // 0068 §6: la lista sellada de acciones del turno; nula en los turnos sin acciones y en los de antes.
        builder.Property(value => value.OfferedActions).HasColumnType("jsonb");
        // Claves, permisos, empresas y huellas de lo que consultó una respuesta de un canal. Texto: el tope lo pone la entidad.
        builder.Property(value => value.ChannelReads).HasColumnType("text");
        builder.Property(value => value.ContextMessageIds).HasColumnType("uuid[]");
        builder.Property(value => value.AdmissionVersion).HasConversion<long?>().HasColumnType("bigint");
    }
}
