using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// El vínculo se va en cascada con la carpeta o con el catálogo. El índice por catálogo es el de las etiquetas y el filtro de los
/// listados.
/// </summary>
internal sealed class FormFolderCatalogConfiguration : IEntityTypeConfiguration<FormFolderCatalog>
{
    public void Configure(EntityTypeBuilder<FormFolderCatalog> builder)
    {
        builder.ToTable("FormFolderCatalogs", Schemas.Tenant);
        builder.HasKey(link => new { link.TenantId, link.FolderId, link.CatalogId });
        builder.HasOne<FormFolder>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.FolderId })
            .HasPrincipalKey(folder => new { folder.TenantId, folder.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<FormCatalog>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.CatalogId })
            .HasPrincipalKey(catalog => new { catalog.TenantId, catalog.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(link => new { link.TenantId, link.CatalogId, link.FolderId });
    }
}
