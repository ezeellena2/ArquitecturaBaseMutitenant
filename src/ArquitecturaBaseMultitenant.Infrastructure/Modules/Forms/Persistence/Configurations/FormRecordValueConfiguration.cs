using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Un valor tipado de una respuesta (E14, §3): <c>CK_FormRecordValues_SingleValue</c> exige exactamente un valor no nulo y el índice
/// <c>(TenantId, CatalogId, ChoiceId)</c> impide borrar opciones de catálogo elegidas por respuestas (decisión 129).
/// </summary>
internal sealed class FormRecordValueConfiguration : IEntityTypeConfiguration<FormRecordValue>
{
    public void Configure(EntityTypeBuilder<FormRecordValue> builder)
    {
        builder.ToTable("FormRecordValues", Schemas.Tenant, table =>
            table.HasCheckConstraint("CK_FormRecordValues_SingleValue",
                $"num_nonnulls(\"TextValue\", \"NumberValue\", \"DateValue\", \"BoolValue\", \"ChoiceId\") = 1 AND (\"NumberValue\" IS NULL OR \"NumberValue\" <> 'NaN') AND ((\"ChoiceId\" IS NOT NULL) = (\"ChoiceLabel\" IS NOT NULL)) AND (\"ChoiceId\" IS NOT NULL OR (\"CatalogId\" IS NULL AND \"ChoiceCode\" IS NULL AND \"ChoiceDetail\" IS NULL AND \"ChoiceValue\" IS NULL AND \"ChoiceFields\" IS NULL)) AND \"Position\" >= 0 AND (\"Type\" = '{nameof(FormQuestionType.MultiChoice)}' OR \"Position\" = 0)"));
        builder.HasKey(val => new { val.TenantId, val.RecordId, val.FieldId, val.Position });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(val => val.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormRecord>().WithMany().HasForeignKey(val => new { val.TenantId, val.RecordId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(val => val.Type).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(val => val.TextValue).HasMaxLength(FormsTextLimits.RecordTextValue);
        builder.Property(val => val.NumberValue).HasPrecision(
            FormCatalogItem.MaxIntegerDigits + FormCatalogItem.MaxDecimalDigits, FormCatalogItem.MaxDecimalDigits);
        builder.Property(val => val.ChoiceLabel).HasMaxLength(FormsTextLimits.ChoiceLabel);
        builder.Property(val => val.ChoiceCode).HasMaxLength(FormsTextLimits.OptionCode);
        builder.Property(val => val.ChoiceDetail).HasMaxLength(FormsTextLimits.OptionDetail);
        builder.Property(val => val.ChoiceValue).HasMaxLength(FormsTextLimits.ChoiceValue);
        builder.Property(val => val.ChoiceFields).HasColumnType("jsonb");
        builder.HasIndex(val => new { val.TenantId, val.CatalogId, val.ChoiceId });
        builder.HasIndex(val => new { val.TenantId, val.FieldId, val.ChoiceId });
        builder.HasIndex(val => new { val.TenantId, val.FieldId, val.NumberValue });
        builder.HasIndex(val => new { val.TenantId, val.FieldId, val.DateValue });
    }
}
