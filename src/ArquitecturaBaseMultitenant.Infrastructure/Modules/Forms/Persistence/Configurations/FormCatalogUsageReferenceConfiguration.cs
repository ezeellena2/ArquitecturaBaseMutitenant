using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>Índice de usos de un catálogo, mantenido por los triggers de la migración FormCatalogReferencesAndCounters.</summary>
internal sealed class FormCatalogUsageReferenceConfiguration : IEntityTypeConfiguration<FormCatalogUsageReference>
{
    public void Configure(EntityTypeBuilder<FormCatalogUsageReference> builder)
    {
        builder.ToTable("FormCatalogReferences", Schemas.Tenant);
        builder.HasKey(reference => new { reference.TenantId, reference.CatalogId, reference.FormId, reference.IsActiveVersion });
        // El prefijo de la PK cubre la búsqueda por catálogo. La relación con el formulario agrega el índice en el otro sentido.
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(reference => new { reference.TenantId, reference.FormId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
