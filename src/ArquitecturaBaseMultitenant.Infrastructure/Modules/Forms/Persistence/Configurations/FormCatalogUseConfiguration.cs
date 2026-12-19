using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormCatalogUseConfiguration : IEntityTypeConfiguration<FormCatalogUse>
{
    public void Configure(EntityTypeBuilder<FormCatalogUse> builder)
    {
        // FormCatalogUseHistory instala la captura y PreventUpdateDelete. La evidencia es independiente de la
        // existencia actual del catálogo y sus dependencias, incluso al reconstruir referencias antiguas.
        builder.ToTable("FormCatalogUses", Schemas.Tenant);
        builder.HasKey(use => new { use.TenantId, use.CatalogId });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(use => use.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
