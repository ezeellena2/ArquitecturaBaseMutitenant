using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatModeChangeConfiguration : IEntityTypeConfiguration<WhatsAppChatModeChange>
{
    public void Configure(EntityTypeBuilder<WhatsAppChatModeChange> builder)
    {
        builder.ToTable("WhatsAppChatModeChanges", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<WhatsAppChat>().WithMany().HasForeignKey(row => new { row.TenantId, row.ChatId }).OnDelete(DeleteBehavior.Cascade);
        builder.Property(row => row.PreviousMode).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Mode).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.Reason).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.TenantId, row.ChatId, row.ChangedAtUtc, row.Id })
            .HasDatabaseName("IX_WhatsAppChatModeChanges_Chat");
        builder.HasIndex(row => new { row.TenantId, row.ChangedAtUtc, row.Id })
            .HasDatabaseName("IX_WhatsAppChatModeChanges_Retention");
        builder.HasIndex(row => new { row.TenantId, row.ChangedByUserId })
            .HasFilter("\"ChangedByUserId\" IS NOT NULL");
    }
}
