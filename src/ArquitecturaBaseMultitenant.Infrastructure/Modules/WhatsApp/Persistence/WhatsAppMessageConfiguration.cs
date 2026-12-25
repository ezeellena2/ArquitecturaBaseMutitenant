using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppMessageConfiguration : IEntityTypeConfiguration<WhatsAppMessage>
{
    internal const string PendingConversationIndex = "IX_WhatsAppMessages_PendingConversation";

    public void Configure(EntityTypeBuilder<WhatsAppMessage> builder)
    {
        builder.ToTable("WhatsAppMessages", Schemas.Identity);
        builder.HasKey(value => value.Id);
        builder.Property(value => value.PhoneNumberId).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.Wamid).HasMaxLength(TextLimits.Description).IsRequired();
        builder.Property(value => value.EventType).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.Direction).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.Kind).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.ReplyId).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.ContentType).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.FailureReason).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.ProtectedFlowResponse);
        builder.Property(value => value.MediaId).HasMaxLength(WhatsAppTextLimits.MetaIdentifier);
        builder.Property(value => value.MediaMimeType).HasMaxLength(TextLimits.FileMediaType);
        builder.Property(value => value.MediaSha256).HasMaxLength(TextLimits.FileSha256);
        builder.Ignore(value => value.IsEcho);
        builder.Ignore(value => value.IsDeliveryFailure);
        builder.Ignore(value => value.IsDeliveryStatus);
        builder.Ignore(value => value.IsFlowReply);
        builder.Ignore(value => value.IsErasedFlowReply);
        builder.Ignore(value => value.IsQueuedInbound);
        builder.HasOne<WhatsAppChannel>().WithMany().HasForeignKey(value => value.ChannelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(value => value.ChannelId);
        builder.Property(value => value.OriginalUserId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(value => value.OriginalMethodId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.HasIndex(value => value.OriginalUserId);
        // El estado de lo que salió por una conversación se lee por su mensaje del outbox (fila «accepted»).
        builder.HasIndex(value => value.OutboxMessageId).HasFilter("\"OutboxMessageId\" IS NOT NULL");
        builder.HasIndex(value => new { value.Direction, value.NextAttemptAtUtc, value.LeaseUntilUtc, value.ReceivedAtUtc });
        // La primera pasada de la cola (lo entrante y los ecos, antes que los estados de entrega) lee en orden solo lo que le
        // queda pendiente, sin recorrer las entregas de una difusión. Se crea con CONCURRENTLY (WhatsAppPendingConversationIndex).
        builder.HasIndex(value => new { value.NextAttemptAtUtc, value.ReceivedAtUtc, value.OccurredAtUtc, value.Id })
            .HasDatabaseName(PendingConversationIndex)
            .HasFilter("\"ProcessedAtUtc\" IS NULL AND \"NextAttemptAtUtc\" IS NOT NULL AND \"EventType\" IN ('inbound', 'echo')");
        builder.HasIndex(value => new { value.PhoneNumberId, value.Wamid, value.EventType }).IsUnique().HasDatabaseName(WhatsAppUniqueKeys.MessageEvent);
        builder.HasIndex(value => new { value.ProcessedAtUtc, value.LeaseUntilUtc, value.ReceivedAtUtc });
        builder.HasIndex(value => value.ReceivedAtUtc);
        builder.HasOne<WhatsAppContact>().WithMany().HasForeignKey(value => value.ContactId).OnDelete(DeleteBehavior.SetNull);
    }
}
