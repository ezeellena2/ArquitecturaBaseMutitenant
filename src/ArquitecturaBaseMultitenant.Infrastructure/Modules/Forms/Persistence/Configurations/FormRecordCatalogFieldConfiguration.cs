using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Los campos de catálogo que selló alguna respuesta por pregunta de formulario (E15, §Datos, F15): clave única
/// <c>(TenantId, DefinitionId, FieldId, CatalogFieldId)</c>, escrita por la captura y leída por las columnas de la planilla.
/// </summary>
internal sealed class FormRecordCatalogFieldConfiguration : IEntityTypeConfiguration<FormRecordCatalogField>
{
    public void Configure(EntityTypeBuilder<FormRecordCatalogField> builder)
    {
        builder.ToTable("FormRecordCatalogFields", Schemas.Tenant);
        builder.HasKey(field => new { field.TenantId, field.DefinitionId, field.FieldId, field.CatalogFieldId });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(field => field.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(field => new { field.TenantId, field.DefinitionId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(field => field.Key).HasMaxLength(FormsTextLimits.FieldKey).IsRequired();
        builder.Property(field => field.Name).HasMaxLength(FormsTextLimits.FieldName).IsRequired();
        builder.Property(field => field.Type).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(field => field.Position).IsRequired();
    }
}
