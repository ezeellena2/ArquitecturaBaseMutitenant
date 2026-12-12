using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormTemplateCategoryConfiguration : IEntityTypeConfiguration<FormTemplateCategory>
{
    public void Configure(EntityTypeBuilder<FormTemplateCategory> builder)
    {
        builder.ToTable("FormTemplateCategories", Schemas.Platform);
        builder.HasKey(category => category.Id);
        builder.Property(category => category.Name).HasMaxLength(FormTemplateLimits.CategoryName);
        builder.HasIndex(category => new { category.Position, category.Id });
        // FormTemplates agrega el índice trigram y la clave de posición única diferida para poder intercambiar dos filas.
    }
}
