namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>
/// Una opción elegida al responder: en opciones propias <see cref="CatalogId"/> es <c>null</c> y <see cref="ChoiceId"/> es el id de la
/// opción de la versión; en opciones dinámicas <see cref="CatalogId"/> identifica el origen y <see cref="ChoiceId"/> el elemento elegido.
/// </summary>
public sealed record StructuredChosenOption(
    Guid ChoiceId,
    string Label,
    Guid? CatalogId = null,
    string? Code = null,
    string? Detail = null,
    string? Value = null)
{
    public override string ToString() => nameof(StructuredChosenOption);
}

/// <summary>El valor decodificado de una pregunta al recibir una respuesta del canal.</summary>
public sealed record StructuredCapturedValue(
    Guid FieldId,
    string? Text = null,
    decimal? Number = null,
    DateOnly? Date = null,
    bool? Bool = null,
    IReadOnlyList<StructuredChosenOption>? Choices = null)
{
    public override string ToString() => nameof(StructuredCapturedValue);
}

/// <summary>La respuesta verificada por el canal que se entrega para su validación y numeración.</summary>
public sealed record StructuredRecordCapture(
    string SourceKey,
    Guid DefinitionId,
    Guid VersionId,
    StructuredRecipient Respondent,
    DateTime SubmittedAtUtc,
    IReadOnlyList<StructuredCapturedValue> Values,
    string? Culture = null)
{
    public override string ToString() => nameof(StructuredRecordCapture);
}

/// <summary>Un valor formateado para mostrar en la tarjeta de una respuesta capturada.</summary>
public sealed record StructuredRecordCardValue(
    Guid FieldId,
    string Label,
    StructuredQuestionType Type,
    string? Value,
    IReadOnlyList<string>? Values = null,
    string? CatalogName = null,
    string? Code = null,
    string? Detail = null)
{
    public override string ToString() => nameof(StructuredRecordCardValue);
}

/// <summary>La tarjeta resumida de una respuesta capturada; sin permiso de lectura de valores, <see cref="Values"/> es <c>null</c>.</summary>
public sealed record StructuredRecordCard(
    Guid RecordId,
    string DisplayNumber,
    string FormName,
    bool CanReadValues,
    IReadOnlyList<StructuredRecordCardValue>? Values,
    int? VersionNumber = null)
{
    public override string ToString() => nameof(StructuredRecordCard);
}

/// <summary>El comprobante devuelto al capturar una respuesta, con su número correlativo y su tarjeta.</summary>
public sealed record StructuredRecordReceipt(
    Guid RecordId,
    int Number,
    string DisplayNumber,
    StructuredRecordCard Card)
{
    public override string ToString() => nameof(StructuredRecordReceipt);
}
