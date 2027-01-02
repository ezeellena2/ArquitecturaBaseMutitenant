using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Los horarios que eligió un operador. Un trabajo sin fila sigue con el horario del código.</summary>
public interface IScheduledJobPolicyRepository
{
    /// <summary>Serializa por trabajo el cambio de horario, el pedido y el comienzo de una corrida, también cuando todavía no hay fila.</summary>
    Task LockAsync(string jobId, CancellationToken ct);

    Task<ScheduledJobPolicy?> GetAsync(string jobId, CancellationToken ct);
    void Add(ScheduledJobPolicy policy);

    Task<IReadOnlyList<ScheduledJobPolicy>> ListAsync(CancellationToken ct);
}
