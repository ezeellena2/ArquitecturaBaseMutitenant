using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class PlatformWhatsAppChatFileConfiguration : IEntityTypeConfiguration<PlatformWhatsAppChatFile>
{
    public void Configure(EntityTypeBuilder<PlatformWhatsAppChatFile> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("PlatformWhatsAppChatFiles", Schemas.Platform);
        builder.HasKey(file => file.Id);
        builder.HasOne<PlatformWhatsAppChat>().WithMany().HasForeignKey(file => file.ChatId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlatformWhatsAppChatMessage>().WithMany().HasForeignKey(file => file.MessageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlatformStoredFile>().WithMany().HasForeignKey(file => file.FileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(file => file.MessageId).IsUnique();
        builder.HasIndex(file => file.FileId).IsUnique().HasFilter("\"FileId\" IS NOT NULL");
        builder.HasIndex(file => new { file.CreatedAtUtc, file.MessageId });
        WhatsAppChatFileConfiguration.ConfigureLink(builder, WhatsAppChatContentConverter.PlatformFileName);
    }
}
