using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Campos del pedido comunes a los canales. No conserva texto sin limpiar ni identificadores de falla libres.</summary>
public sealed class CreateHelpdeskRequest(HelpdeskRequestType? type, string? title, string? description,
    HelpdeskVisibility? visibility, string? lastTraceId, Guid? videoGrantId = null, int? videoGrantCount = null)
{
    public HelpdeskRequestType? Type { get; } = type;
    public string? Title { get; } = TextNormalizer.Clean(title);
    public string? Description { get; } = TextNormalizer.Clean(description);
    public HelpdeskVisibility? Visibility { get; } = visibility;
    public Guid? VideoGrantId { get; } = videoGrantId;

    // El enlazador del formulario devuelve solo el primer valor de los campos escalares.
    internal int? VideoGrantCount { get; } = videoGrantCount;

    // ProblemDetailsMapper entrega el id de la actividad W3C. No se copia texto adjunto al identificador.
    public string? LastTraceId { get; } = lastTraceId is { Length: 55 }
        && ActivityContext.TryParse(lastTraceId, null, out var context)
        && context.TraceId != default && context.SpanId != default ? lastTraceId : null;

    public override string ToString() => nameof(CreateHelpdeskRequest);
}
