using System.Collections.Frozen;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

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
    IReadOnlyList<StructuredChosenOption>? Choices = null,
    StructuredRecordLocation? Location = null)
{
    public Email? Email { get; init; }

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
    public IReadOnlyList<StructuredCapturedFile> Files { get; init; } = [];
    public StructuredCapturedRows? Rows { get; init; }
    /// <summary>Método de teléfono verificado al recibir la respuesta del miembro. Se revalida antes de guardar.</summary>
    internal Guid? RespondentPhoneMethodId { get; init; }
    /// <summary>Cuenta verificada que mandó la ubicación. Se usa solo para cercar y ejecutar su purga.</summary>
    public Guid? LocationAccountId { get; init; }
    /// <summary>Campos malformados que el guardado rechaza cuando su condición los muestra.</summary>
    public IReadOnlySet<Guid> InvalidFieldIds { get; init; } = FrozenSet<Guid>.Empty;
    public Guid? SuggestedByRecordId { get; init; }
    public Guid? SourceDocumentId { get; init; }
    public Guid? SourceConversationId { get; init; }
    public Guid? SourceAttachmentFieldId { get; init; }

    public static string DocumentSourceKey(Guid documentId) => $"document:{documentId:D}";

    public override string ToString() => nameof(StructuredRecordCapture);
}

/// <summary>Ítems visitados en orden, incluido un arreglo vacío cuando un ítem no tiene valores.</summary>
public sealed record StructuredCapturedRows(Guid BlockFieldId, IReadOnlyList<IReadOnlyList<StructuredCapturedValue>> Items)
{
    public override string ToString() => nameof(StructuredCapturedRows);
}

/// <summary>Un archivo verificado de la respuesta, en su posición dentro de la pregunta (desde cero).</summary>
public sealed record StructuredCapturedFile(Guid FieldId, int Position, VerifiedFile File)
{
    public override string ToString() => nameof(StructuredCapturedFile);
}

/// <summary>Identidad del archivo anunciado por el canal para recuperar una respuesta ya guardada, sin volver a bajarlo.</summary>
public sealed record StructuredRecordFileFingerprint(Guid FieldId, int Position, string Sha256, string FileName, long? ByteLength = null)
{
    public override string ToString() => nameof(StructuredRecordFileFingerprint);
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
    public Guid? DefinitionId { get; init; }
    public IReadOnlyList<StructuredRecordFileResponse>? Files { get; init; }

    public override string ToString() => nameof(StructuredRecordCard);
}

/// <summary>El comprobante devuelto al capturar una respuesta, con su número correlativo y su tarjeta.</summary>
public sealed record StructuredRecordReceipt(
    Guid RecordId,
    int Number,
    string DisplayNumber,
    StructuredRecordCard Card)
{
    public IReadOnlyList<StructuredRecordSuggestion> Suggestions { get; init; } = [];

    public override string ToString() => nameof(StructuredRecordReceipt);
}
