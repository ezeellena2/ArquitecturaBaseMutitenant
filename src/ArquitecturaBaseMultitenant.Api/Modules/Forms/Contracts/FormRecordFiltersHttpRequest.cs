using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Filtros privados de respuestas que viajan únicamente en el cuerpo JSON (E15, §Contrato): nunca por query, URL ni logs.
/// <c>companies</c> admite identificadores de empresa o <c>"none"</c>; hasta 20 condiciones y 100 valores por lista.
/// </summary>
public sealed record FormRecordFiltersHttpRequest(
    string? Search,
    IReadOnlyList<string>? Companies,
    IReadOnlyList<FormRecordRespondentFilterHttpInput>? Respondents,
    IReadOnlyList<int>? Versions,
    FormRecordReceivedFilterHttpInput? Received,
    IReadOnlyList<FormRecordConditionHttpInput>? Conditions)
{
    public IReadOnlyList<string>? Channel { get; init; }
    public IReadOnlyList<FormRecordState>? State { get; init; }
    public bool? UnresolvedActions { get; init; }

    public override string ToString() => nameof(FormRecordFiltersHttpRequest);
}

/// <summary>Persona elegida en el filtro «Cargó»: cuenta de miembro o contacto de cliente (E15, precisión 6).</summary>
public sealed record FormRecordRespondentFilterHttpInput(FormRespondentKind? Kind, Guid? Id)
{
    public override string ToString() => nameof(FormRecordRespondentFilterHttpInput);
}

/// <summary>Rango de fecha de recepción: por <c>preset</c> en la zona de quien consulta o <c>fromUtc</c>/<c>toUtc</c> con fin exclusivo (E15, precisión 8).</summary>
public sealed record FormRecordReceivedFilterHttpInput(FormRecordReceivedPreset? Preset, DateTime? FromUtc, DateTime? ToUtc)
{
    public override string ToString() => nameof(FormRecordReceivedFilterHttpInput);
}

/// <summary>Una condición sobre una pregunta del formulario (<c>contains</c>, <c>equals</c>, <c>gte</c>, <c>lte</c>, <c>in</c>, <c>anyOf</c>, <c>answered</c>, <c>unanswered</c> o <c>notAsked</c>, E15).</summary>
public sealed record FormRecordConditionHttpInput(Guid? FieldId, string? Operator, IReadOnlyList<string>? Values)
{
    public override string ToString() => nameof(FormRecordConditionHttpInput);
}
