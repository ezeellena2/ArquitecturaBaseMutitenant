using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatFileConfiguration : IEntityTypeConfiguration<WhatsAppChatFile>
{
    public void Configure(EntityTypeBuilder<WhatsAppChatFile> builder)
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable("WhatsAppChatFiles", Schemas.Tenant);
        builder.HasKey(file => new { file.TenantId, file.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(file => file.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WhatsAppChat>().WithMany().HasForeignKey(file => new { file.TenantId, file.ChatId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WhatsAppChatMessage>().WithMany().HasForeignKey(file => new { file.TenantId, file.MessageId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(file => new { file.TenantId, file.FileId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(file => new { file.TenantId, file.MessageId }).IsUnique();
        builder.HasIndex(file => new { file.TenantId, file.FileId }).IsUnique().HasFilter("\"FileId\" IS NOT NULL");
        builder.HasIndex(file => new { file.TenantId, file.CreatedAtUtc, file.MessageId });
        // ADR 0080: los pendientes del turno de cada organización y el descubrimiento del rescate; CONCURRENTLY en migración.
        builder.HasIndex(file => new { file.TenantId, file.NextAttemptAtUtc }, "IX_WhatsAppChatFiles_DueDownloads")
            .HasFilter(DueDownloadsFilter);
        ConfigureLink(builder, WhatsAppChatContentConverter.OrganizationFileName);
    }

    /// <summary>Los vínculos que esperan su descarga, la parte que ven los índices parciales del turno (ADR 0080).</summary>
    internal const string DueDownloadsFilter = "\"State\" IN ('Pending', 'Retrying')";

    internal static void ConfigureLink<T>(EntityTypeBuilder<T> builder, WhatsAppChatContentConverter converter) where T : WhatsAppChatFileBase
    {
        builder.Property(file => file.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(file => file.MetaMediaId).HasMaxLength(WhatsAppTextLimits.MetaIdentifier);
        builder.Property(file => file.MediaType).HasMaxLength(TextLimits.FileMediaType);
        builder.Property(file => file.Sha256).HasMaxLength(TextLimits.FileSha256);
        builder.Property(file => file.DeclaredFileName).HasConversion(converter).HasColumnType("bytea");
        // La migración le da 0 por defecto en la base, para los vínculos que escribe la versión anterior (ADR 0060).
        builder.Property(file => file.Attempts);
        builder.Ignore(file => file.CanDownload);
    }
}
