using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

internal sealed class AssistantAudioConfiguration : IEntityTypeConfiguration<AssistantAudio>
{
    private const string Purpose = "ArquitecturaBaseMultitenant.Assistant.AudioTranscript.v1";

    public void Configure(EntityTypeBuilder<AssistantAudio> builder)
    {
        builder.ToTable("AssistantAudios", Schemas.Tenant);
        builder.HasKey(audio => new { audio.TenantId, audio.Id });
        builder.HasIndex(audio => new { audio.TenantId, audio.RequestId }).IsUnique();
        builder.HasIndex(audio => new { audio.TenantId, audio.OwnerUserId, audio.Id });
        builder.HasIndex(audio => new { audio.TenantId, audio.ConversationId, audio.Id });
        builder.HasIndex(audio => new { audio.TenantId, audio.CreatedAtUtc, audio.Id }).HasFilter("\"ConversationId\" IS NULL");
        builder.HasIndex(audio => new { audio.CreatedAtUtc, audio.TenantId }).HasFilter("\"ConversationId\" IS NULL");
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(audio => new { audio.TenantId, audio.FileId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssistantConversation>().WithMany().HasForeignKey(audio => new { audio.TenantId, audio.ConversationId })
            .HasConstraintName("FK_AssistantAudios_Conversation").OnDelete(DeleteBehavior.Restrict);
        builder.Property(audio => audio.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>().WithMany().HasForeignKey(audio => audio.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(audio => audio.ProviderModelId).HasMaxLength(TextLimits.ShortName);
        builder.Property(audio => audio.Transcript).HasColumnType("bytea")
            .HasConversion(value => ScopedProtectedText.Protect(Purpose, ProtectedTextScope.Organization, value),
                value => ScopedProtectedText.Unprotect(Purpose, ProtectedTextScope.Organization, value));
    }
}
