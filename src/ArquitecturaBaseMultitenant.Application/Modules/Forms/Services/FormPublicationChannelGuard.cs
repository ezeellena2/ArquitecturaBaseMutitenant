using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Protege las llamadas al canal que <see cref="FormPublicationService"/> hace fuera de toda UoW (§6.4): el cupo de consultas
/// interactivas a Meta por organización y minuto, y una sola resolución «Salió»/«No salió» por publicación a la vez, entre todas
/// las copias. El canal guarda su decisión antes que Formularios y en su propia transacción: sin este lugar, «Salió» y «No salió»
/// a la vez pasarían las dos la lectura del estado, y la que pierde ya habría cambiado los bindings aunque Formularios la
/// rechace. Sin Redis el lugar es de cada copia (ADR 0058) y la carrera queda solo entre copias distintas.
/// </summary>
internal sealed class FormPublicationChannelGuard(IFormMetaCallQuotaService metaCallQuota, IExclusiveSlots slots)
{
    private const string ResolutionScope = "form-publication-resolution";

    /// <summary>Admite una consulta a Meta, o devuelve el error del cupo.</summary>
    public Task<Result> AdmitMetaCallAsync(CancellationToken ct) => metaCallQuota.AdmitAsync(ct);

    /// <summary>
    /// Toma la resolución de la publicación antes de leer su estado, y la conserva hasta que se libera. <c>null</c> si otra
    /// persona la está resolviendo: el llamador responde como si ya estuviera resuelta.
    /// </summary>
    public Task<IAsyncDisposable?> TryHoldResolutionAsync(Guid publicationId, CancellationToken ct) =>
        slots.TryTakeAsync(ResolutionScope, publicationId, ct);
}
