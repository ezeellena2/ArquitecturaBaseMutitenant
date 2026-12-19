using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormCatalogHistoryKeyConfiguration : IEntityTypeConfiguration<FormCatalogHistoryKey>
{
    public void Configure(EntityTypeBuilder<FormCatalogHistoryKey> builder)
    {
        // FormCatalogCapture registra el alta y las opciones que desaparecen. La clave sobrevive al DELETE
        // para que un reintento de la versión anterior no deje una sugerencia sin origen.
        builder.ToTable("FormCatalogHistoryKeys", Schemas.Tenant);
        builder.HasKey(key => new { key.TenantId, key.IsOption, key.ReferenceId });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(key => key.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
