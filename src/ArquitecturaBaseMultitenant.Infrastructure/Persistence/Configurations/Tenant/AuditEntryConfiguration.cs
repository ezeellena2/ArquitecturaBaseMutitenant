using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Mapea el historial de cambios privado de cada organización con su actor, acción y diferencias en JSON. El índice permite leerlo por fecha dentro del tenant.</summary>
internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries", Schemas.Tenant);
        builder.HasKey(entry => new { entry.TenantId, entry.Id });
        builder.Property(entry => entry.ActorKind).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(entry => entry.Action).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(entry => entry.EntityType).HasMaxLength(TextLimits.OrganizationName).IsRequired();
        builder.Property(entry => entry.Changes).HasColumnType("jsonb").IsRequired();
        builder.Property(entry => entry.Channel).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(entry => new { entry.TenantId, entry.OccurredAtUtc, entry.Id });
        // El filtro por canal: son pocas filas entre todo el historial, y sin este índice se recorrería entero.
        builder.HasIndex(entry => new { entry.TenantId, entry.Channel, entry.OccurredAtUtc, entry.Id })
            .HasDatabaseName("IX_AuditEntries_Channel")
            .HasFilter("\"Channel\" IS NOT NULL");
        // ADR 0062: el alta de una invitación nombra a la persona de las entradas de una invitación que ya se purgó.
        builder.HasIndex(entry => new { entry.TenantId, entry.EntityId })
            .HasDatabaseName("IX_AuditEntries_InvitationCreated")
            .HasFilter("\"EntityType\" = 'Invitation' AND \"Action\" = 'Created'");
    }
}
