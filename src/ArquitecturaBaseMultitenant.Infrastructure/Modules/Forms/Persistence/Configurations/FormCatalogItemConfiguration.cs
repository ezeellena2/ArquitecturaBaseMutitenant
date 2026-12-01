using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Una opción de un catálogo a mano (E12, §3), con FK compuesta a su catálogo. El código y la posición son únicos por catálogo
/// con dos restricciones diferidas que crea la migración en SQL (<c>UniqueKeys</c>, C4): EF no sabe hacerlas diferidas. La opción
/// copia el tipo de su catálogo (<c>ValueType</c>), que entra en la FK compuesta, así que la base exige que sea el del catálogo,
/// y <c>CK_FormCatalogItems_ValueType_Value</c> exige que el valor guardado sea el de ese tipo (KAN-145); el dominio lo valida
/// antes, bajo el bloqueo del catálogo. Los valores de los campos (E13) van en jsonb, por clave, con <c>{}</c> por defecto en la
/// base para la fila que da de alta la versión anterior (0060), y un GIN <c>jsonb_path_ops</c> para encontrar con <c>@&gt;</c>
/// las opciones que usan un valor.
/// </summary>
internal sealed class FormCatalogItemConfiguration : IEntityTypeConfiguration<FormCatalogItem>
{
    public void Configure(EntityTypeBuilder<FormCatalogItem> builder)
    {
        // CK_FormCatalogItems_SingleValue va antes alfabéticamente que CK_FormCatalogItems_ValueType_Value; el trigger fill_form_catalog_item_value_type completa ValueType en altas de la versión anterior (ADR 0060).
        builder.ToTable("FormCatalogItems", Schemas.Tenant, table =>
        {
            table.HasCheckConstraint("CK_FormCatalogItems_SingleValue", "\"NumberValue\" IS NULL OR \"DateValue\" IS NULL");
            table.HasCheckConstraint("CK_FormCatalogItems_ValueType_Value",
                $"(\"ValueType\" = '{nameof(FormCatalogValueType.Text)}' AND \"NumberValue\" IS NULL AND \"DateValue\" IS NULL) OR (\"ValueType\" = '{nameof(FormCatalogValueType.WholeNumber)}' AND \"NumberValue\" IS NOT NULL AND \"NumberValue\" <> 'NaN' AND \"NumberValue\" = trunc(\"NumberValue\") AND \"DateValue\" IS NULL) OR (\"ValueType\" = '{nameof(FormCatalogValueType.DecimalNumber)}' AND \"NumberValue\" IS NOT NULL AND \"NumberValue\" <> 'NaN' AND \"DateValue\" IS NULL) OR (\"ValueType\" = '{nameof(FormCatalogValueType.Date)}' AND \"NumberValue\" IS NULL AND \"DateValue\" IS NOT NULL)");
        });
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>().WithMany().HasForeignKey(value => value.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormCatalog>().WithMany().HasForeignKey(value => new { value.TenantId, value.CatalogId, value.ValueType })
            .HasPrincipalKey(value => new { value.TenantId, value.Id, value.ValueType }).OnDelete(DeleteBehavior.Cascade);
        builder.Property(value => value.ValueType).HasConversion<string>().HasMaxLength(ArquitecturaBaseMultitenant.Domain.Common.TextLimits.ShortName).IsRequired();
        builder.Property(value => value.Code).HasMaxLength(FormsTextLimits.OptionCode).IsRequired();
        builder.Property(value => value.CodeNormalized).HasMaxLength(FormsTextLimits.OptionCode).IsRequired();
        builder.Property(value => value.Text).HasMaxLength(FormsTextLimits.OptionText).IsRequired();
        builder.Property(value => value.Detail).HasMaxLength(FormsTextLimits.OptionDetail);
        builder.Property(value => value.NumberValue).HasPrecision(FormCatalogItem.MaxIntegerDigits + FormCatalogItem.MaxDecimalDigits,
            FormCatalogItem.MaxDecimalDigits);
        builder.Property(value => value.FieldValuesJson).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb").IsRequired();
        builder.HasIndex(value => value.FieldValuesJson).HasMethod("gin").HasOperators("jsonb_path_ops");
    }
}
