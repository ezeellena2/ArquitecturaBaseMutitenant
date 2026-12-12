using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormRecordRowValueConfiguration : IEntityTypeConfiguration<FormRecordRowValue>
{
    public void Configure(EntityTypeBuilder<FormRecordRowValue> builder)
    {
        builder.ToTable("FormRecordRowValues", Schemas.Tenant, table =>
        {
            table.HasCheckConstraint("CK_FormRecordRowValues_Position",
                $""" "RowPosition" BETWEEN 0 AND {FormDraftLogic.MaxRows - 1} AND "BlockFieldId" <> "FieldId" """);
            table.HasCheckConstraint("CK_FormRecordRowValues_SingleValue", FormRecordValueConstraints.SingleValue);
            table.HasCheckConstraint("CK_FormRecordRowValues_Currency", FormRecordValueConstraints.Currency);
            table.HasCheckConstraint("CK_FormRecordRowValues_AllowedType",
                """ "Type" IN ('ShortText', 'LongText', 'Number', 'Date', 'YesNo', 'Choice', 'Calculation') """);
        });
        builder.HasKey(row => new { row.TenantId, row.RecordId, row.BlockFieldId, row.RowPosition, row.FieldId });
        builder.HasOne<FormRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.RecordId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(row => row.Type).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.TextValue).HasMaxLength(FormsTextLimits.RecordTextValue);
        builder.Property(row => row.NumberValue).HasPrecision(
            FormCatalogItem.MaxIntegerDigits + FormCatalogItem.MaxDecimalDigits, FormCatalogItem.MaxDecimalDigits);
        builder.Property(row => row.Currency).HasColumnType("character(3)");
        builder.Property(row => row.ChoiceLabel).HasMaxLength(FormsTextLimits.ChoiceLabel);
        builder.Property(row => row.ChoiceCode).HasMaxLength(FormsTextLimits.OptionCode);
        builder.Property(row => row.ChoiceDetail).HasMaxLength(FormsTextLimits.OptionDetail);
        builder.Property(row => row.ChoiceValue).HasMaxLength(FormsTextLimits.ChoiceValue);
        builder.Property(row => row.ChoiceFields).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.TenantId, row.CatalogId, row.ChoiceId });
        // Los filtros y conteos de una pregunta del bloque la buscan por su valor, como FormRecordValues (E15). Los crea con
        // CONCURRENTLY la migración FormRecordRowValuesReadIndexes.
        builder.HasIndex(row => new { row.TenantId, row.FieldId, row.ChoiceId });
        builder.HasIndex(row => new { row.TenantId, row.FieldId, row.NumberValue });
        builder.HasIndex(row => new { row.TenantId, row.FieldId, row.DateValue });
        // El índice de texto con f_unaccent es SQL de la migración FormLogic.
    }
}
