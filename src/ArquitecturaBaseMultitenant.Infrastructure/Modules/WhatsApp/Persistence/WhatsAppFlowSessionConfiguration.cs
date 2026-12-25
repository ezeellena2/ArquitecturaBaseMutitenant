using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Mapeo EF de <see cref="WhatsAppFlowSession"/> en <c>tenant."WhatsAppFlowSessions"</c> con RLS de organización (E14, §3 y B8).</summary>
internal sealed class WhatsAppFlowSessionConfiguration : IEntityTypeConfiguration<WhatsAppFlowSession>
{
    public void Configure(EntityTypeBuilder<WhatsAppFlowSession> builder)
    {
        builder.ToTable("WhatsAppFlowSessions", Schemas.Tenant, table =>
            table.HasCheckConstraint(
                "CK_WhatsAppFlowSessions_Recipient",
                "(\"Inbox\" = 'Internal' AND \"RecipientContactId\" IS NULL) OR (\"Inbox\" = 'Customers' AND \"RecipientUserId\" IS NULL AND \"RecipientContactId\" IS NOT NULL)"));

        builder.HasKey(row => new { row.TenantId, row.Id });

        builder.HasOne<Domain.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(row => row.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<WhatsAppChat>()
            .WithMany()
            .HasForeignKey(row => new { row.TenantId, row.ConversationId })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<WhatsAppFlowBinding>()
            .WithMany()
            .HasForeignKey(row => new { row.TenantId, row.BindingId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<WhatsAppCustomer>()
            .WithMany()
            .HasForeignKey(row => new { row.TenantId, row.RecipientContactId })
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(row => row.Inbox).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.FormName).HasMaxLength(WhatsAppFlowLimits.ScreenTitle).IsRequired();
        builder.Property(row => row.Culture).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.TokenHash).HasMaxLength(WhatsAppFlowLimits.ContentHashLength).IsRequired();
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.RecordNumber).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.ErrorCode).HasMaxLength(WhatsAppFlowLimits.ErrorCode);
        builder.Property(row => row.ErrorFieldLabel).HasMaxLength(TextLimits.PersonName);
        builder.Property(row => row.ProtectedOffer);
        builder.Property(row => row.ProtectedPrefill);
        builder.Property(row => row.SentByAssistant).HasDefaultValue(false);
        builder.Property(row => row.ProtectedLocation);
        builder.Property(row => row.LocationState).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.OfferHash).HasMaxLength(WhatsAppFlowLimits.ContentHashLength);

        builder.HasIndex(row => row.TokenHash)
            .IsUnique()
            .HasDatabaseName(WhatsAppUniqueKeys.FlowSessionTokenHash);

        builder.HasIndex(row => new { row.TenantId, row.ResponseMessageId })
            .IsUnique()
            .HasFilter("\"ResponseMessageId\" IS NOT NULL")
            .HasDatabaseName(WhatsAppUniqueKeys.FlowSessionResponseMessage);

        builder.HasIndex(row => new { row.TenantId, row.ConversationId });
        // La cuenta va primero: la baja pregunta en qué organizaciones está, y adentro de una se buscan las dos por igualdad.
        builder.HasIndex(row => new { row.LocationAccountId, row.TenantId })
            .HasFilter("\"LocationAccountId\" IS NOT NULL");

        builder.HasIndex(row => new { row.TenantId, row.ConversationId, row.SentAtUtc, row.Id })
            .HasDatabaseName("IX_WhatsAppFlowSessions_ResendCandidates")
            .HasFilter("\"State\" = 'Pending' AND \"SentByUserId\" IS NOT NULL AND \"ResponseMessageId\" IS NULL");

        builder.HasIndex(row => new { row.TenantId, row.ConversationId, row.SentAtUtc, row.Id }, "IX_WhatsAppFlowSessions_ChatPrefill")
            .HasFilter("\"State\" = 'Pending' AND \"ResponseMessageId\" IS NULL AND \"ReplacedBySessionId\" IS NULL AND \"LocationState\" IS DISTINCT FROM 'Requested'");

        builder.HasIndex(row => new { row.TenantId, row.BindingId });

        builder.HasIndex(row => new { row.TenantId, row.BindingId }, "IX_WhatsAppFlowSessions_OpenBinding")
            .HasFilter("\"State\" IN ('Pending', 'Receiving')");

        // KAN-456: sesiones con oferta cifrada pendiente de limpiar por vencimiento o cierre; CONCURRENTLY en migración.
        builder.HasIndex(row => new { row.TenantId, row.ExpiresAtUtc, row.Id })
            .HasDatabaseName("IX_WhatsAppFlowSessions_ActiveOffer")
            .HasFilter("\"ProtectedOffer\" IS NOT NULL");

        builder.HasIndex(row => new { row.TenantId, row.ExpiresAtUtc, row.Id }, "IX_WhatsAppFlowSessions_ActivePayload")
            .HasFilter("\"ProtectedOffer\" IS NOT NULL OR \"ProtectedLocation\" IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.SentAtUtc, row.Id }, "IX_WhatsAppFlowSessions_RetainedPrefill")
            .HasFilter("\"ProtectedPrefill\" IS NOT NULL");
    }
}
