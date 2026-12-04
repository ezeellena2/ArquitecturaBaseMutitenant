using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Una fila del listado «Formularios» (E14 y E15, decisión 79), con las preguntas del borrador, el último cambio, la versión activa,
/// el resumen de la última publicación y, con <c>formrecords.read</c>, la cantidad de respuestas y la última recibida.
/// </summary>
public sealed record FormSummaryResponse(Guid Id, string Name, string Prefix, FormAudience Audience, FormStatus Status,
    int QuestionCount, DateTime UpdatedAtUtc, int? ActiveVersionNumber, DateTime? PublishedAtUtc,
    FormSummaryPublicationResponse? Publication, int? RecordCount = null, FormLastRecordSummaryResponse? LastRecord = null)
{
    public override string ToString() => nameof(FormSummaryResponse);
}

/// <summary>La última respuesta recibida de un formulario (<c>Number = LastRecordNumber</c>, E15, precisión 3).</summary>
public sealed record FormLastRecordSummaryResponse(Guid Id, string DisplayNumber, DateTime SubmittedAtUtc)
{
    public override string ToString() => nameof(FormLastRecordSummaryResponse);
}

/// <summary>
/// Una fila de <c>GET /api/organization/forms/overview</c> para quien tiene <c>formrecords.read</c> sin <c>forms.read</c> (E15, 79):
/// solo formularios publicados, con el nombre de su versión activa.
/// </summary>
public sealed record FormOverviewResponse(Guid Id, string Name, string Prefix, int RecordCount,
    FormLastRecordSummaryResponse? LastRecord)
{
    public override string ToString() => nameof(FormOverviewResponse);
}

/// <summary>El estado y el número de versión de la última publicación del formulario en la fila del listado.</summary>
public sealed record FormSummaryPublicationResponse(FormPublicationState State, int VersionNumber);

/// <summary>Solo el total del resumen del listado («4 formularios», E14, decisión 262).</summary>
public sealed record FormFilterCountsResponse(int All);
