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
    public override string ToString() => nameof(FormStoredRecordValueRow);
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
    public override string ToString() => nameof(FormStoredRecordSnapshotRow);
}
