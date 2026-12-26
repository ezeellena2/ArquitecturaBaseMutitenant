using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// El vínculo se va en cascada con la carpeta o con el formulario. El índice por formulario es el de las etiquetas y el filtro de los
/// listados.
/// </summary>
internal sealed class FormFolderFormConfiguration : IEntityTypeConfiguration<FormFolderForm>
{
    public void Configure(EntityTypeBuilder<FormFolderForm> builder)
    {
        builder.ToTable("FormFolderForms", Schemas.Tenant);
        builder.HasKey(link => new { link.TenantId, link.FolderId, link.FormId });
        builder.HasOne<FormFolder>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.FolderId })
            .HasPrincipalKey(folder => new { folder.TenantId, folder.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<FormDefinition>().WithMany()
            .HasForeignKey(link => new { link.TenantId, link.FormId })
            .HasPrincipalKey(form => new { form.TenantId, form.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(link => new { link.TenantId, link.FormId, link.FolderId });
    }
}
