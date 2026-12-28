using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Legal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Platform;

/// <summary>El pedido pertenece a la identidad global, nunca a la organización desde la que se solicitó.</summary>
internal sealed class DataExportConfiguration : IEntityTypeConfiguration<DataExport>
{
    public void Configure(EntityTypeBuilder<DataExport> builder)
    {
        builder.ToTable("DataExports", Schemas.Platform);
        builder.HasKey(item => item.Id);
        builder.Property(item => item.RecipientKey).HasMaxLength(DataExport.RecipientKeyLength);
        builder.Property(item => item.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.HasOne<Infrastructure.Identity.ApplicationUser>().WithMany()
            .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => item.UserId).IsUnique().HasFilter("\"State\" IN ('Queued', 'Processing')");
        builder.HasIndex(item => new { item.UserId, item.Id });
        builder.HasIndex(item => item.FileId).IsUnique().HasFilter("\"FileId\" IS NOT NULL");
        builder.HasIndex(item => new { item.ExpiresAtUtc, item.Id }).HasFilter("\"FileId\" IS NOT NULL");
    }
}
