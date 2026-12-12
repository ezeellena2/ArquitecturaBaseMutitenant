using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>La migración FormCatalogDetailProjections crea estos usos junto con la referencia de catálogo de la que dependen.</summary>
internal sealed class FormCatalogFieldReferenceConfiguration : IEntityTypeConfiguration<FormCatalogFieldReference>
{
    public void Configure(EntityTypeBuilder<FormCatalogFieldReference> builder)
    {
        builder.ToTable("FormCatalogFieldReferences", Schemas.Tenant);
        builder.HasKey(reference => new
        {
            reference.TenantId,
            reference.CatalogId,
            reference.CatalogFieldId,
            reference.ByFilter,
            reference.FormId,
            reference.QuestionFieldId,
            reference.IsActiveVersion,
        });
        builder.HasOne<FormCatalogUsageReference>().WithMany().HasForeignKey(reference => new
        {
            reference.TenantId,
            reference.CatalogId,
            reference.FormId,
            reference.IsActiveVersion,
        }).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_FormCatalogFieldReferences_FormCatalogReferences");
        builder.HasIndex(reference => new
        {
            reference.TenantId,
            reference.CatalogId,
            reference.FormId,
            reference.IsActiveVersion,
        }).HasDatabaseName("IX_FormCatalogFieldReferences_FormVersion");
        builder.Property(reference => reference.QuestionLabel).IsRequired();
        // En FormLogic, la pregunta de la fila es la del cálculo. Su tipo es excluyente con presentación y filtro.
        builder.Property(reference => reference.ByCalculation).HasDefaultValue(false);
    }
}
