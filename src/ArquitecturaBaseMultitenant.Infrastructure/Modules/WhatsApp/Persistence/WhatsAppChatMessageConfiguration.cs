using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Mensajes de las conversaciones de la organización; un identificador de Meta entra una sola vez.</summary>
internal sealed class WhatsAppChatMessageConfiguration : IEntityTypeConfiguration<WhatsAppChatMessage>
{
    public void Configure(EntityTypeBuilder<WhatsAppChatMessage> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("WhatsAppChatMessages", Schemas.Tenant);
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        WhatsAppChatMapping.ConfigureMessage(builder, WhatsAppChatContentConverter.Organization);
        builder.Property(value => value.FormNoticeKind).HasConversion<string>().HasMaxLength(ArquitecturaBaseMultitenant.Domain.Common.TextLimits.ShortName);
        builder.Property(value => value.FormNoticeName).HasConversion(WhatsAppChatContentConverter.Organization).HasColumnType("bytea");
        builder.Property(value => value.Transcript).HasConversion(WhatsAppChatContentConverter.Organization).HasColumnType("bytea");
        builder.Property(value => value.SharedContactData).HasConversion(WhatsAppChatContentConverter.Organization).HasColumnType("bytea");
        builder.HasOne<WhatsAppChat>().WithMany().HasForeignKey(value => new { value.TenantId, value.ChatId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(value => new { value.TenantId, value.ChatId, value.CreatedAtUtc, value.Id });
        builder.HasIndex(value => new { value.TenantId, value.Wamid }).IsUnique().HasFilter("\"Wamid\" IS NOT NULL");
        builder.HasIndex(value => new { value.TenantId, value.OutboxMessageId });
        builder.HasIndex(value => new { value.TenantId, value.FormActionNoticeId }).IsUnique()
            .HasFilter("\"FormActionNoticeId\" IS NOT NULL");
        // La cuenta va primero: la baja pregunta en qué organizaciones está, y adentro de una se buscan las dos por igualdad.
        builder.HasIndex(value => new { value.LocationAccountId, value.TenantId })
            .HasFilter("\"LocationAccountId\" IS NOT NULL");
        // KAN-456: descubrimiento y purga de mensajes con contenido retenido; CONCURRENTLY en migración.
        builder.HasIndex(value => new { value.TenantId, value.CreatedAtUtc, value.Id })
            .HasDatabaseName("IX_WhatsAppChatMessages_RetainedContent")
            .HasFilter("\"Text\" IS NOT NULL OR \"AuthorName\" IS NOT NULL");
        builder.HasIndex(value => new { value.TenantId, value.CreatedAtUtc, value.Id }, "WhatsAppChatAudioRetention")
            .HasDatabaseName("IX_WhatsAppChatMessages_RetainedAudio")
            .HasFilter("\"Transcript\" IS NOT NULL OR \"TranscriptionFailed\" IS NOT NULL");
        builder.HasIndex(value => new { value.TenantId, value.CreatedAtUtc, value.Id }, "WhatsAppChatSharedContactRetention")
            .HasDatabaseName("IX_WhatsAppChatMessages_RetainedSharedContact")
            .HasFilter("\"SharedContactData\" IS NOT NULL");
        // ADR 0080 (KAN-705 y KAN-706): los audios que esperan su transcripción y los avisos que esperan su copia, por
        // organización y próxima vez, para el turno de cada una y el rescate; CONCURRENTLY en migración (WhatsAppTurnIndexes).
        builder.HasIndex(value => new { value.TenantId, value.NextAttemptAtUtc }, "IX_WhatsAppChatMessages_DueTranscriptions")
            .HasFilter("\"NextAttemptAtUtc\" IS NOT NULL AND \"MediaKind\" = 'Audio'");
        builder.HasIndex(value => new { value.TenantId, value.NextAttemptAtUtc }, "IX_WhatsAppChatMessages_DueNoticeCopies")
            .HasFilter("\"NextAttemptAtUtc\" IS NOT NULL AND \"FormActionNoticeId\" IS NOT NULL");
    }
}
