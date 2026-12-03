using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Una fila del listado «Formularios» (E14, §5 y decisión 79), con las preguntas del borrador, el último cambio, la versión activa
/// y, si hay una publicación abierta o fallida reciente, su resumen.
/// </summary>
public sealed record FormSummaryResponse(Guid Id, string Name, string Prefix, FormAudience Audience, FormStatus Status,
    int QuestionCount, DateTime UpdatedAtUtc, int? ActiveVersionNumber, DateTime? PublishedAtUtc,
    FormSummaryPublicationResponse? Publication)
{
    public override string ToString() => nameof(FormSummaryResponse);
}

/// <summary>El estado y el número de versión de la última publicación del formulario en la fila del listado.</summary>
public sealed record FormSummaryPublicationResponse(FormPublicationState State, int VersionNumber);

/// <summary>Solo el total del resumen del listado («4 formularios», E14, decisión 262).</summary>
public sealed record FormFilterCountsResponse(int All);
