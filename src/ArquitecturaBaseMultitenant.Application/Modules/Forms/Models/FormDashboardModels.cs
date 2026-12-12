using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// El tablero de respuestas (<c>POST /api/organization/forms/{id}/records/dashboard</c>, E15, B9): los filtros de la planilla, sin
/// validar, y por qué período se agrupa (<c>Day</c> si no viene). Los filtros nunca se vuelcan en <see cref="ToString"/> ni en los logs.
/// </summary>
public sealed record FormDashboardRequest(FormRecordFiltersInput? Filters, FormDashboardPeriod? Period)
{
    public override string ToString() => nameof(FormDashboardRequest);
}

/// <summary>Los ajustes personales del tablero que reemplazan todo, sin validar (E15, B9): lo quitado y qué cuenta cada tarjeta.</summary>
public sealed record UpdateFormDashboardSettingsRequest(
    IReadOnlyList<string>? HiddenCards,
    IReadOnlyDictionary<string, string>? CountBy)
{
    public override string ToString() => nameof(UpdateFormDashboardSettingsRequest);
}

/// <summary>
/// Lo que lee el tablero además de los filtros (E15, B9): la zona de quien mira y el período con que se agrupa, desde cuándo se leen
/// los períodos (los últimos 366) y las preguntas de número y de elegir de la versión activa, que son sus tarjetas.
/// </summary>
public sealed record FormDashboardQuery(
    string TimeZoneId,
    FormDashboardPeriod Period,
    DateTime BucketsFromUtc,
    IReadOnlyList<Guid> NumberFieldIds,
    IReadOnlyList<Guid> ChoiceFieldIds)
{
    public override string ToString() => nameof(FormDashboardQuery);
}

/// <summary>Cuántas respuestas cumplen los filtros y cuándo llegaron la primera y la última (E15, B9).</summary>
public sealed record FormDashboardCounts(int Total, DateTime? FirstUtc, DateTime? LastUtc)
{
    public override string ToString() => nameof(FormDashboardCounts);
}

/// <summary>Una pregunta de número en las respuestas que cumplen los filtros: cuántas la respondieron, su suma, su mínimo y su máximo.</summary>
public sealed record FormDashboardNumberRow(Guid FieldId, int Count, decimal Sum, decimal Min, decimal Max)
{
    public override string ToString() => nameof(FormDashboardNumberRow);
}

/// <summary>
/// Un período del tablero, con la fecha civil de su inicio en la zona de quien mira: cuántas respuestas llegaron (sin
/// <see cref="FieldId"/>) o el total de una pregunta de número (con él).
/// </summary>
public sealed record FormDashboardBucketRow(Guid? FieldId, DateOnly Start, int Count, decimal Total)
{
    public override string ToString() => nameof(FormDashboardBucketRow);
}

/// <summary>
/// Una opción elegida de una pregunta de elegir o un valor de sí o no (<see cref="Bool"/>), con cuántas respuestas la tienen y la
/// última vez que apareció, que desempata el orden.
/// </summary>
public sealed record FormDashboardOptionRow(Guid FieldId, Guid? ChoiceId, bool? Bool, int Count, DateTime LastUtc)
{
    public override string ToString() => nameof(FormDashboardOptionRow);
}

/// <summary>Cuántas respuestas contestaron una pregunta de elegir o de sí o no.</summary>
public sealed record FormDashboardAnsweredRow(Guid FieldId, int Count)
{
    public override string ToString() => nameof(FormDashboardAnsweredRow);
}

/// <summary>
/// La suma de una pregunta de número (<see cref="NumberFieldId"/>) en las respuestas de una fila del tablero: las que contestaron una
/// pregunta de elegir (sin opción), las que eligieron una opción, las de «Otras» o las de una persona.
/// </summary>
public sealed record FormDashboardSumRow(FormDashboardRowKey Key, Guid NumberFieldId, decimal Sum)
{
    public override string ToString() => nameof(FormDashboardSumRow);
}

/// <summary>
/// La clave de una fila del tablero: una pregunta (<see cref="FieldId"/>) con su opción o su valor de sí o no, o una persona
/// (<see cref="Kind"/> con su cuenta o su contacto; una cuenta dada de baja no tiene id).
/// </summary>
public sealed record FormDashboardRowKey(
    Guid? FieldId = null,
    Guid? ChoiceId = null,
    bool? Bool = null,
    FormRespondentKind? Kind = null,
    Guid? UserId = null,
    Guid? ContactId = null,
    bool Others = false)
{
    public override string ToString() => nameof(FormDashboardRowKey);
}

/// <summary>Quién cargó: una persona con cuántas respuestas cargó y la última, entre las primeras del reparto.</summary>
public sealed record FormDashboardRespondentRow(FormRespondentKind Kind, Guid? UserId, Guid? ContactId, int Count, DateTime LastUtc)
{
    public FormDashboardRowKey Key => new(Kind: Kind, UserId: UserId, ContactId: ContactId);

    /// <summary>El id de quien cargó: la cuenta de un miembro o el contacto de un cliente; <c>null</c> si no queda.</summary>
    public Guid? RespondentId => Kind == FormRespondentKind.Member ? UserId : ContactId;

    public override string ToString() => nameof(FormDashboardRespondentRow);
}

/// <summary>Lo que el tablero lee de una vez (E15, B9): los totales, los números, los períodos, las opciones y las primeras personas.</summary>
public sealed record FormDashboardSourceResponse(
    FormDashboardCounts Counts,
    IReadOnlyList<FormDashboardNumberRow> Numbers,
    IReadOnlyList<FormDashboardBucketRow> Buckets,
    IReadOnlyList<FormDashboardOptionRow> Options,
    IReadOnlyList<FormDashboardAnsweredRow> Answered,
    IReadOnlyList<FormDashboardSumRow> AnsweredSums,
    IReadOnlyList<FormDashboardRespondentRow> Respondents)
{
    public IReadOnlyList<FormDashboardStateResponse> States { get; init; } = [];

    public override string ToString() => nameof(FormDashboardSourceResponse);
}

/// <summary>
/// Las filas que muestra el tablero, ya decididas (E15, B9): las opciones de cada pregunta, las preguntas con «Otras» (con las opciones
/// que sí se muestran) y las personas. El lector suma los números de cada una y pone la última etiqueta sellada de las opciones.
/// </summary>
public sealed record FormDashboardShownQuery(
    IReadOnlyList<FormDashboardRowKey> Options,
    IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> OthersShownChoiceIds,
    IReadOnlyList<FormDashboardRowKey> Respondents,
    IReadOnlyList<Guid> NumberFieldIds)
{
    public override string ToString() => nameof(FormDashboardShownQuery);
}

/// <summary>Cuántas respuestas eligieron alguna opción que no se muestra de una pregunta: su fila «Otras».</summary>
public sealed record FormDashboardOthersRow(Guid FieldId, int Count)
{
    public override string ToString() => nameof(FormDashboardOthersRow);
}

/// <summary>La última etiqueta sellada de una opción que se muestra, entre todas las respuestas del formulario.</summary>
public sealed record FormDashboardLabelRow(Guid FieldId, Guid ChoiceId, string? Label)
{
    public override string ToString() => nameof(FormDashboardLabelRow);
}

/// <summary>Las sumas, «Otras» y las etiquetas de las filas que muestra el tablero, leídas de una vez (E15, B9).</summary>
public sealed record FormDashboardBreakdownResponse(
    IReadOnlyList<FormDashboardSumRow> Sums,
    IReadOnlyList<FormDashboardOthersRow> Others,
    IReadOnlyList<FormDashboardLabelRow> Labels)
{
    public override string ToString() => nameof(FormDashboardBreakdownResponse);
}
