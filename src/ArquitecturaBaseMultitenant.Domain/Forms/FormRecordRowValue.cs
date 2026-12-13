using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Un valor sellado de un ítem. La cantidad del bloque cuenta también los ítems sin valores.</summary>
public sealed class FormRecordRowValue : FormRecordStoredValue, ITenantOwned, IGrowsWithoutBound
{
    private FormRecordRowValue() { }

    public Guid TenantId { get; private set; }
    public Guid RecordId { get; private set; }
    public Guid BlockFieldId { get; private set; }
    public short RowPosition { get; private set; }
    public Guid FieldId { get; private set; }

    public static FormRecordRowValue From(Guid blockFieldId, short rowPosition, FormRecordValue value,
        bool redactChoicePresentation = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (blockFieldId == Guid.Empty || blockFieldId == value.FieldId)
            throw new ArgumentException("A different block field id is required.", nameof(blockFieldId));
        ArgumentOutOfRangeException.ThrowIfNegative(rowPosition);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowPosition, FormDraftLogic.MaxRows);
        if (value.Type is FormQuestionType.Rows or FormQuestionType.Photo or FormQuestionType.Document or FormQuestionType.MultiChoice)
            throw new ArgumentException("The question type does not belong in a row.", nameof(value));

        var redact = redactChoicePresentation && value.ChoiceId is not null;
        return new FormRecordRowValue
        {
            RecordId = value.RecordId,
            BlockFieldId = blockFieldId,
            FieldId = value.FieldId,
            RowPosition = rowPosition,
            Type = value.Type,
            TextValue = value.TextValue,
            NumberValue = value.NumberValue,
            Currency = value.Currency,
            DateValue = value.DateValue,
            BoolValue = value.BoolValue,
            ChoiceId = value.ChoiceId,
            ChoiceLabel = redact ? string.Empty : value.ChoiceLabel,
            CatalogId = value.CatalogId,
            ChoiceCode = value.ChoiceCode,
            ChoiceDetail = redact ? null : value.ChoiceDetail,
            ChoiceValue = value.ChoiceValue,
            ChoiceFields = value.ChoiceFields,
        };
    }
}
