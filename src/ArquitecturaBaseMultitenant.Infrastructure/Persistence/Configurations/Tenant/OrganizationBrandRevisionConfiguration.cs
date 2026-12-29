using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Vincula cada versión a la marca de la misma organización y conserva solo el id de quien la guardó.</summary>
internal sealed class OrganizationBrandRevisionConfiguration : IEntityTypeConfiguration<OrganizationBrandRevision>
{
    public void Configure(EntityTypeBuilder<OrganizationBrandRevision> builder)
    {
        builder.ToTable("OrganizationBrandRevisions", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasIndex(row => new { row.TenantId, row.Number }).IsUnique()
            .HasDatabaseName(UniqueKeys.OrganizationBrandRevision);
        builder.HasOne<OrganizationBrand>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.BrandId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(row => row.SavedByUserId).OnDelete(DeleteBehavior.Restrict);
        OrganizationBrandConfiguration.ConfigureValues(builder);
    }
}
