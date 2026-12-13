using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Valor proyectado de una respuesta guardada para construir su tarjeta o comprobar idempotencia (E14, B9 y B10).</summary>
public sealed record FormStoredRecordValueRow(
    Guid RecordId,
    Guid FieldId,
    short Position,
    FormQuestionType Type,
    string? TextValue,
    decimal? NumberValue,
    DateOnly? DateValue,
    bool? BoolValue,
    Guid? ChoiceId,
    string? ChoiceLabel,
    Guid? CatalogId,
    string? ChoiceCode,
    string? ChoiceDetail,
    string? ChoiceValue)
{
    public string? Currency { get; init; }

    /// <summary>La única proyección de un valor guardado a su fila: la usan la respuesta recién escrita y la que ya estaba.</summary>
    public static FormStoredRecordValueRow From(FormRecordValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(
            value.RecordId,
            value.FieldId,
            value.Position,
            value.Type,
            value.TextValue,
            value.NumberValue,
            value.DateValue,
            value.BoolValue,
            value.ChoiceId,
            value.ChoiceLabel,
            value.CatalogId,
            value.ChoiceCode,
            value.ChoiceDetail,
            value.ChoiceValue)
        {
            Currency = value.Currency,
        };
    }

    public override string ToString() => nameof(FormStoredRecordValueRow);
}

/// <summary>Un valor de ítem separado del ordinal y la identidad del bloque de la respuesta.</summary>
public sealed record FormStoredRecordItemValueRow(Guid BlockFieldId, short RowPosition, FormStoredRecordValueRow Value)
{
    public static FormStoredRecordItemValueRow From(FormRecordRowValue row) =>
        new(row.BlockFieldId, row.RowPosition, new FormStoredRecordValueRow(row.RecordId, row.FieldId, 0, row.Type,
            row.TextValue, row.NumberValue, row.DateValue, row.BoolValue, row.ChoiceId, row.ChoiceLabel, row.CatalogId,
            row.ChoiceCode, row.ChoiceDetail, row.ChoiceValue)
        { Currency = row.Currency });

    public override string ToString() => nameof(FormStoredRecordItemValueRow);
}

/// <summary>Proyección en lote de una respuesta guardada junto con la versión con que se selló y el prefijo del formulario (E14, B9 y B10).</summary>
public sealed record FormStoredRecordSnapshotRow(
    Guid RecordId,
    Guid DefinitionId,
    Guid VersionId,
    int VersionNumber,
    string Prefix,
    string FormName,
    int Number,
    string SourceKey,
    FormRespondentKind RespondentKind,
    Guid? RespondentUserId,
    Guid? RespondentContactId,
    string QuestionsJson,
    IReadOnlyList<FormStoredRecordValueRow> Values)
{
    public Guid[] HiddenFieldIds { get; init; } = [];
    public DateTime SubmittedAtUtc { get; init; }
    public Guid? SuggestedByRecordId { get; init; }
    public Guid? SourceDocumentId { get; init; }
    public IReadOnlyList<FormStoredRecordItemValueRow> ItemValues { get; init; } = [];

    /// <summary>Una respuesta escrita con la versión con que se selló y el prefijo de su formulario.</summary>
    public static FormStoredRecordSnapshotRow From(FormRecord record, FormDefinition definition, FormVersion version,
        IEnumerable<FormRecordValue> values, IEnumerable<FormRecordRowValue>? itemValues = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(values);
        return new(
            record.Id,
            record.DefinitionId,
            record.VersionId,
            version.Number,
            definition.Prefix,
            version.Name,
            record.Number,
            record.SourceKey,
            record.RespondentKind,
            record.RespondentUserId,
            record.RespondentContactId,
            version.QuestionsJson,
            [.. values.Select(FormStoredRecordValueRow.From)])
        {
            HiddenFieldIds = record.HiddenFieldIds,
            SubmittedAtUtc = record.SubmittedAtUtc,
            SuggestedByRecordId = record.SuggestedByRecordId,
            SourceDocumentId = record.SourceDocumentId,
            ItemValues = itemValues is null ? [] : [.. itemValues.Select(FormStoredRecordItemValueRow.From)],
        };
    }

    public override string ToString() => nameof(FormStoredRecordSnapshotRow);
}

/// <summary>Instantánea sellada de una versión publicada de un formulario para armar columnas y filtros una vez por pedido (E15, B3).</summary>
public sealed record FormRecordVersionSnapshotRow(
    Guid Id,
    int Number,
    string Name,
    string QuestionsJson)
{
    public override string ToString() => nameof(FormRecordVersionSnapshotRow);
}

/// <summary>Un campo de catálogo registrado en <c>FormRecordCatalogFields</c> para una pregunta del formulario (E15, B3 y F15).</summary>
public sealed record FormRecordSealedCatalogFieldRow(
    Guid FieldId,
    Guid CatalogFieldId,
    string Key,
    string Name,
    FormCatalogFieldType Type,
    int Position)
{
    public override string ToString() => nameof(FormRecordSealedCatalogFieldRow);
}

/// <summary>Resumen de un catálogo referenciado por las versiones publicadas de un formulario, con sus campos activos y quitados (E15, B3).</summary>
public sealed record FormRecordCatalogSummaryRow(
    Guid CatalogId,
    string Name,
    FormCatalogSource Source,
    FormCatalogValueType ValueType,
    IReadOnlyList<FormCatalogField> Fields)
{
    public override string ToString() => nameof(FormRecordCatalogSummaryRow);
}

/// <summary>Insumo leído una vez por pedido para construir el esquema unificado de respuestas de un formulario (E15, B3 y B4).</summary>
public sealed record FormRecordSchemaSourceRow(
    Guid DefinitionId,
    string DraftName,
    string Prefix,
    Guid? ActiveVersionId,
    IReadOnlyList<FormRecordVersionSnapshotRow> PublishedVersions,
    IReadOnlyList<FormRecordSealedCatalogFieldRow> SealedCatalogFields,
    IReadOnlyDictionary<Guid, FormRecordCatalogSummaryRow> CatalogsById)
{
    public DateTime? DeactivatedAtUtc { get; init; }

    public FormAudience? ActiveAudience { get; init; }
    public bool Approvals { get; init; }

    public override string ToString() => nameof(FormRecordSchemaSourceRow);
}

/// <summary>Una versión publicada ya deserializada una sola vez dentro del esquema del pedido (E15, B3).</summary>
public sealed record FormRecordParsedVersion(
    Guid Id,
    int Number,
    string Name,
    IReadOnlyList<FormDraftQuestion> Questions,
    IReadOnlySet<Guid> QuestionFieldIds)
{
    public override string ToString() => nameof(FormRecordParsedVersion);
}

/// <summary>
/// Subcolumna de campo de catálogo resuelta para una pregunta «De un catálogo» (E15, precisión 1 y 264), con el papel del campo (E16):
/// la planilla oculta por defecto las de un <see cref="FormCatalogFieldRole.Filter"/>.
/// </summary>
public sealed record FormRecordSchemaSubcolumn(
    string ColumnKey,
    Guid FieldId,
    Guid CatalogFieldId,
    string Key,
    string Name,
    string Label,
    FormCatalogFieldType Type,
    bool Retired,
    bool Sortable,
    FormCatalogFieldRole Role = FormCatalogFieldRole.Data)
{
    public override string ToString() => nameof(FormRecordSchemaSubcolumn);
}

/// <summary>Pregunta unificada entre versiones publicadas, con las versiones donde existió y sus subcolumnas de catálogo (E15, B3 y B4).</summary>
public sealed record FormRecordSchemaQuestion(
    string ColumnKey,
    Guid FieldId,
    string Label,
    FormQuestionType Type,
    bool Retired,
    bool Sortable,
    int? Decimals,
    Guid? CatalogId,
    IReadOnlySet<Guid> AskedInVersionIds,
    IReadOnlyList<FormRecordSchemaSubcolumn> Subcolumns)
{
    public Guid? RowsOf { get; init; }
    public string? Currency { get; init; }

    public override string ToString() => nameof(FormRecordSchemaQuestion);
}

/// <summary>Esquema inmutable de un pedido sobre las respuestas de un formulario, con versiones fijas y columnas listas (E15, B3 y B4).</summary>
public sealed record FormRecordSchema(
    Guid DefinitionId,
    FormRecordColumnsResponse Response,
    IReadOnlyList<FormRecordParsedVersion> Versions,
    IReadOnlySet<Guid> VersionIds,
    IReadOnlyDictionary<int, Guid> VersionIdsByNumber,
    IReadOnlyDictionary<Guid, FormRecordParsedVersion> VersionsById,
    IReadOnlyList<FormRecordSchemaQuestion> Questions,
    IReadOnlyDictionary<Guid, FormRecordSchemaQuestion> QuestionsById,
    IReadOnlyDictionary<(Guid FieldId, Guid CatalogFieldId), FormRecordSchemaSubcolumn> SubcolumnsById,
    IReadOnlyDictionary<Guid, FormRecordCatalogSummaryRow> CatalogsById)
{
    public Guid? OwnRespondentUserId { get; init; }

    public override string ToString() => nameof(FormRecordSchema);
}
