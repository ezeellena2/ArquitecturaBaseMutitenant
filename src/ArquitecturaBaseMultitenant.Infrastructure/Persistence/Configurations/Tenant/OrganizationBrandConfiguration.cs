using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Una marca privada por organización. La marca y sus versiones admiten las mismas elecciones.</summary>
internal sealed class OrganizationBrandConfiguration : IEntityTypeConfiguration<OrganizationBrand>
{
    public void Configure(EntityTypeBuilder<OrganizationBrand> builder)
    {
        builder.ToTable("OrganizationBrands", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasIndex(row => row.TenantId).IsUnique().HasDatabaseName(UniqueKeys.OrganizationBrand);
        builder.HasOne<TenantEntity>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        ConfigureValues(builder);
    }

    internal static void ConfigureValues<T>(EntityTypeBuilder<T> builder) where T : class
    {
        builder.Property(nameof(OrganizationBrand.Primary)).HasMaxLength(BrandColor.Length);
        builder.Property(nameof(OrganizationBrand.Menu)).HasMaxLength(BrandColor.Length);
        builder.Property(nameof(OrganizationBrand.MenuAccent)).HasMaxLength(BrandColor.Length);
        builder.Property(nameof(OrganizationBrand.TopBar)).HasMaxLength(BrandColor.Length);
        builder.Property(nameof(OrganizationBrand.Header)).HasMaxLength(BrandColor.Length);
        builder.Property(nameof(OrganizationBrand.AlternateRow)).HasMaxLength(BrandColor.Length);
        builder.Property(nameof(OrganizationBrand.Font)).HasMaxLength(TextLimits.ShortCode).IsRequired();
    }
}
