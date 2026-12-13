using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un valor tipado de una <see cref="FormRecord"/> (E14, §3 y T11). Una pregunta opcional sin respuesta no tiene fila; en «Elegir
/// varias» se guarda una fila por opción elegida con <see cref="Position"/> de 0 a 19 en el orden recibido.
/// </summary>
public sealed class FormRecordValue : FormRecordStoredValue, ITenantOwned, IGrowsWithoutBound
{
    private FormRecordValue() { }

    public Guid TenantId { get; private set; }
    public Guid RecordId { get; private set; }
    public Guid FieldId { get; private set; }
    public short Position { get; private set; }

    public static FormRecordValue ForText(Guid recordId, Guid fieldId, FormQuestionType type, string value)
    {
        RequireIds(recordId, fieldId);
        if (type is not (FormQuestionType.ShortText or FormQuestionType.LongText))
            throw new ArgumentOutOfRangeException(nameof(type));
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > FormsTextLimits.RecordTextValue)
            throw new ArgumentException("TextValue exceeds its maximum length.", nameof(value));

        return new FormRecordValue { RecordId = recordId, FieldId = fieldId, Position = 0, Type = type, TextValue = value };
    }

    public static FormRecordValue ForEmail(Guid recordId, Guid fieldId, Email value)
    {
        RequireIds(recordId, fieldId);
        ArgumentNullException.ThrowIfNull(value);
        return new FormRecordValue { RecordId = recordId, FieldId = fieldId, Position = 0, Type = FormQuestionType.Email, TextValue = value.Value };
    }

    public static FormRecordValue ForNumber(Guid recordId, Guid fieldId, decimal value) =>
        ForNumeric(recordId, fieldId, FormQuestionType.Number, value);

    public static FormRecordValue ForCalculation(Guid recordId, Guid fieldId, decimal value, CurrencyCode? currency = null) =>
        ForNumeric(recordId, fieldId, FormQuestionType.Calculation, value, currency);

    public static FormRecordValue ForLocation(Guid recordId, Guid fieldId, short position, decimal value)
    {
        RequireIds(recordId, fieldId);
        if (position is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(position));
        return new FormRecordValue { RecordId = recordId, FieldId = fieldId, Position = position, Type = FormQuestionType.Location, NumberValue = value };
    }

    public static FormRecordValue ForRows(Guid recordId, Guid fieldId, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, FormDraftLogic.MaxRows);
        return ForNumeric(recordId, fieldId, FormQuestionType.Rows, count);
    }

    private static FormRecordValue ForNumeric(Guid recordId, Guid fieldId, FormQuestionType type, decimal value,
        CurrencyCode? currency = null)
    {
        RequireIds(recordId, fieldId);
        var canonical = FormCatalogValueText.Number(value);
        var unsigned = canonical.StartsWith('-') ? canonical[1..] : canonical;
        var dot = unsigned.IndexOf('.', StringComparison.Ordinal);
        var integerPart = dot < 0 ? unsigned : unsigned[..dot];
        var decimalPart = dot < 0 ? string.Empty : unsigned[(dot + 1)..];
        if (integerPart.TrimStart('0').Length > FormCatalogItem.MaxIntegerDigits
            || decimalPart.TrimEnd('0').Length > FormCatalogItem.MaxDecimalDigits)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "NumberValue exceeds numeric(28, 10) bounds.");
        }

        return new FormRecordValue
        {
            RecordId = recordId,
            FieldId = fieldId,
            Position = 0,
            Type = type,
            NumberValue = value,
            Currency = currency?.Value,
        };
    }

    public static FormRecordValue ForDate(Guid recordId, Guid fieldId, DateOnly value)
    {
        RequireIds(recordId, fieldId);
        return new FormRecordValue
        {
            RecordId = recordId,
            FieldId = fieldId,
            Position = 0,
            Type = FormQuestionType.Date,
            DateValue = value,
        };
    }

    public static FormRecordValue ForYesNo(Guid recordId, Guid fieldId, bool value)
    {
        RequireIds(recordId, fieldId);
        return new FormRecordValue
        {
            RecordId = recordId,
            FieldId = fieldId,
            Position = 0,
            Type = FormQuestionType.YesNo,
            BoolValue = value,
        };
    }

    public static FormRecordValue ForChoice(Guid recordId, Guid fieldId, FormQuestionType type, short position,
        Guid choiceId, string choiceLabel, Guid? catalogId = null, string? choiceCode = null, string? choiceDetail = null,
        string? choiceValue = null, string? choiceFieldsJson = null)
    {
        RequireIds(recordId, fieldId);
        if (type is not (FormQuestionType.Choice or FormQuestionType.MultiChoice))
            throw new ArgumentOutOfRangeException(nameof(type));
        if (position < 0 || (type == FormQuestionType.Choice && position != 0) || position >= FormDraft.MaxMultiChoiceOptions)
            throw new ArgumentOutOfRangeException(nameof(position));
        if (choiceId == Guid.Empty) throw new ArgumentException("A choice id is required.", nameof(choiceId));
        ArgumentException.ThrowIfNullOrWhiteSpace(choiceLabel);
        var cleanLabel = choiceLabel.Trim();
        if (cleanLabel.Length > FormsTextLimits.ChoiceLabel)
            throw new ArgumentException("ChoiceLabel exceeds its maximum length.", nameof(choiceLabel));
        if (catalogId == Guid.Empty) throw new ArgumentException("CatalogId cannot be empty.", nameof(catalogId));
        if (catalogId is null && (choiceCode is not null || choiceDetail is not null || choiceValue is not null || choiceFieldsJson is not null))
            throw new ArgumentException("Catalog metadata requires a catalog id.");

        var cleanCode = string.IsNullOrWhiteSpace(choiceCode) ? null : choiceCode.Trim();
        var cleanDetail = string.IsNullOrWhiteSpace(choiceDetail) ? null : choiceDetail.Trim();
        var cleanValue = string.IsNullOrWhiteSpace(choiceValue) ? null : choiceValue.Trim();
        if (cleanCode?.Length > FormsTextLimits.OptionCode)
            throw new ArgumentException("ChoiceCode exceeds its maximum length.", nameof(choiceCode));
        if (cleanDetail?.Length > FormsTextLimits.OptionDetail)
            throw new ArgumentException("ChoiceDetail exceeds its maximum length.", nameof(choiceDetail));
        if (cleanValue?.Length > FormsTextLimits.ChoiceValue)
            throw new ArgumentException("ChoiceValue exceeds its maximum length.", nameof(choiceValue));

        return new FormRecordValue
        {
            RecordId = recordId,
            FieldId = fieldId,
            Position = position,
            Type = type,
            ChoiceId = choiceId,
            ChoiceLabel = cleanLabel,
            CatalogId = catalogId,
            ChoiceCode = cleanCode,
            ChoiceDetail = cleanDetail,
            ChoiceValue = cleanValue,
            ChoiceFields = string.IsNullOrWhiteSpace(choiceFieldsJson) ? null : choiceFieldsJson,
        };
    }

    private static void RequireIds(Guid recordId, Guid fieldId)
    {
        if (recordId == Guid.Empty) throw new ArgumentException("A record id is required.", nameof(recordId));
        if (fieldId == Guid.Empty) throw new ArgumentException("A field id is required.", nameof(fieldId));
    }
}
