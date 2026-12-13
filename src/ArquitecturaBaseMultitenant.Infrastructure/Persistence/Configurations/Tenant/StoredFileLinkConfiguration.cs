using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

internal sealed class StoredFileLinkConfiguration : IEntityTypeConfiguration<StoredFileLink>
{
    public void Configure(EntityTypeBuilder<StoredFileLink> builder)
    {
        builder.ToTable("StoredFileLinks", Schemas.Tenant);
        builder.HasKey(link => new { link.TenantId, link.Id });
        builder.Property(link => link.Use).HasMaxLength(TextLimits.FileUse).IsRequired();
        builder.HasIndex(link => new { link.TenantId, link.FileId, link.Use, link.ResourceId }).IsUnique();
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(link => new { link.TenantId, link.FileId }).OnDelete(DeleteBehavior.Restrict);
    }
}
