using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Conversaciones privadas de la organización: una por número, remitente y bandeja. Se borran con su contacto (D4).</summary>
internal sealed class WhatsAppChatConfiguration : IEntityTypeConfiguration<WhatsAppChat>
{
    public void Configure(EntityTypeBuilder<WhatsAppChat> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("WhatsAppChats", Schemas.Tenant);
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        WhatsAppChatMapping.Configure(builder, WhatsAppChatContentConverter.Organization);
        builder.Property(value => value.Inbox).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.LastFormMessageId);
        builder.Property(value => value.AttentionMode).HasConversion<string>().HasMaxLength(TextLimits.ShortName)
            .HasDefaultValue(WhatsAppAttentionMode.Person);
        builder.Property(value => value.Pinned).HasDefaultValue(false);
        builder.Property(value => value.NeedsPersonReason).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.AssistantBurstTraceParent).HasMaxLength(WhatsAppChat.AssistantTraceParentLength);
        builder.HasIndex(value => new { value.TenantId, value.ChannelId, value.WaId, value.Inbox }).IsUnique();
        builder.HasIndex(value => new { value.TenantId, value.Inbox, value.LastMessageAtUtc, value.Id });
        builder.HasIndex(value => new { value.TenantId, value.Inbox, value.LastMessageAtUtc, value.Id }, "IX_WhatsAppChats_NeedsPerson")
            .HasFilter("\"NeedsPersonAtUtc\" IS NOT NULL");
        // KAN-118: «Sin tomar» y el conteo de la insignia miran solo AssigneeUserId IS NULL; «Mías» filtra por AssigneeUserId
        // dentro de la bandeja, en el orden de último mensaje. El conteo de tomadas por integrante usa el segundo cuando las
        // personas pedidas tienen una parte de la bandeja; si tienen casi toda, puede leerla por otro (TenantId, Inbox, …). La
        // migración WhatsAppChatIndexes los crea con CONCURRENTLY, en SQL a mano.
        builder.HasIndex(value => new { value.TenantId, value.Inbox, value.LastMessageAtUtc, value.Id }, "IX_WhatsAppChats_Untaken")
            .HasFilter("\"AssigneeUserId\" IS NULL");
        builder.HasIndex(value => new { value.TenantId, value.Inbox, value.AssigneeUserId, value.LastMessageAtUtc, value.Id },
            "IX_WhatsAppChats_Assignee");
        builder.HasIndex(value => new { value.TenantId, value.Inbox, value.TeamId, value.WaitingSinceUtc });
        builder.HasIndex(value => new { value.TenantId, value.CustomerId });
        // KAN-456: descubrimiento y purga de vistas previas retenidas; CONCURRENTLY en migración.
        builder.HasIndex(value => new { value.TenantId, value.LastMessageAtUtc, value.Id })
            .HasDatabaseName("IX_WhatsAppChats_RetainedPreview")
            .HasFilter("\"LastMessagePreview\" IS NOT NULL");
        // ADR 0080 (KAN-705): las ráfagas que esperan el turno del asistente de su organización y el rescate; CONCURRENTLY en
        // migración (WhatsAppTurnIndexes).
        builder.HasIndex(value => new { value.TenantId, value.NextAttemptAtUtc }, "IX_WhatsAppChats_DueAssistantBursts")
            .HasFilter("\"NextAttemptAtUtc\" IS NOT NULL AND \"AssistantBurstMessageId\" IS NOT NULL");
        builder.HasOne<WhatsAppCustomer>().WithMany().HasForeignKey(value => new { value.TenantId, value.CustomerId }).OnDelete(DeleteBehavior.Cascade);
    }
}
