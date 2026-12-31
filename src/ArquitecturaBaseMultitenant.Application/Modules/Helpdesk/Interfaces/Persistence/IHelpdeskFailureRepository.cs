using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Serializa las altas del día y las repeticiones de una misma huella dentro de la transacción del llamador.</summary>
internal interface IHelpdeskFailureRepository
{
    /// <summary>
    /// Bloquea primero el cupo del ámbito y día UTC, después la clave del incidente incluso si falta.
    /// Relee el tope vigente y la resolución bajo ambos bloqueos. Sin ámbito autorizado devuelve cupo nulo.
    /// </summary>
    Task<(HelpdeskFailureQuota? Quota, HelpdeskFailureIncident? Incident)> LockAsync(
        HelpdeskFailureKey key, DateOnly day, CancellationToken ct);

    /// <summary>
    /// Prepara el cambio completo de Plataforma bajo los mismos bloqueos, sin confirmar ni enviar.
    /// Solo Reopen solicita la reapertura de la resolución marcada. La proyección de organización es independiente.
    /// </summary>
    void Stage(HelpdeskFailureWrite change);
}
