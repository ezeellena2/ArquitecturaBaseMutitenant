using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Lee el vínculo de Plataforma del alta autorizada en el servidor. La organización identifica el origen,
/// nunca aporta conexión ni cupo. Ante ausencia o indisponibilidad devolver null. B6 revalida bajo bloqueo.
/// </summary>
internal interface IPlatformClassificationReader
{
    Task<PlatformClassificationRow?> FindAsync(Guid organizationId, Guid requestId, CancellationToken ct);
}
