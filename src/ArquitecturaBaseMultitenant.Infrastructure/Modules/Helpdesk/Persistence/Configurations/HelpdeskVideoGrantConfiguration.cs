using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Una única revisión por cadena y una reserva por archivo provisional, siempre en la misma organización.</summary>
internal sealed class HelpdeskVideoGrantConfiguration : IEntityTypeConfiguration<HelpdeskVideoGrant>
{
    public void Configure(EntityTypeBuilder<HelpdeskVideoGrant> builder)
    {
        builder.ToTable("HelpdeskVideoGrants", Schemas.Tenant, table =>
        {
            table.HasCheckConstraint("CK_HelpdeskVideoGrants_Window",
                """("ByteLength" > 0 AND "Revision" >= 0 AND "ExpiresAtUtc" > "CreatedAtUtc")""");
            table.HasCheckConstraint("CK_HelpdeskVideoGrants_Transfer", """NOT "Consumed" OR "CompletedFileId" IS NULL""");
        });
        builder.HasKey(item => new { item.TenantId, item.Id });
        // Una copia anterior no manda el formato: solo admitía MP4.
        builder.Property(item => item.MediaType).HasMaxLength(TextLimits.ShortName).HasDefaultValue(FileMediaTypes.VideoMp4);
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(item => item.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(item => new { item.TenantId, item.CompletedFileId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.TenantId, item.ChainId, item.Revision }).IsUnique();
        builder.HasIndex(item => new { item.TenantId, item.CompletedFileId }).IsUnique().HasFilter("\"CompletedFileId\" IS NOT NULL");
        builder.HasIndex(item => new { item.TenantId, item.UserId, item.CreatedAtUtc, item.Id });
        builder.HasIndex(item => new { item.TenantId, item.ExpiresAtUtc, item.Id });
        // La migración HelpdeskVideos limita el descubrimiento de vencimientos a los identificadores de organización.
        builder.HasIndex(item => new { item.ExpiresAtUtc, item.TenantId });
    }
}
