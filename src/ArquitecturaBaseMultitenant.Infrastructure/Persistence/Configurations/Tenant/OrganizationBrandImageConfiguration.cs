using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Una fila por organización y clase de imagen, con sus archivos de la misma organización.</summary>
internal sealed class OrganizationBrandImageConfiguration : IEntityTypeConfiguration<OrganizationBrandImage>
{
    public void Configure(EntityTypeBuilder<OrganizationBrandImage> builder)
    {
        builder.ToTable("OrganizationBrandImages", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.Ignore(row => row.Current);
        builder.Ignore(row => row.Previous);
        builder.HasIndex(row => new { row.TenantId, row.Kind }).IsUnique().HasDatabaseName(UniqueKeys.OrganizationBrandImage);
        builder.HasOne<TenantEntity>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.CurrentFileId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.TenantId, row.PreviousFileId }).OnDelete(DeleteBehavior.Restrict);
    }
}
