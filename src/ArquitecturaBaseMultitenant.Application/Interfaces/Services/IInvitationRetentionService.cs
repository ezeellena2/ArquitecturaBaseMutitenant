using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// ADR 0062: la retención de las invitaciones de la organización activa. La llama un trabajo de fondo con
/// <c>TenantJobRunner</c>, una organización por vez y un lote por vez, cada uno en su transacción.
/// </summary>
public interface IInvitationRetentionService
{
    /// <summary>
    /// Descubre las organizaciones con invitaciones para borrar: cerradas o vencidas sin aceptar, con el plazo cumplido (KAN-456).
    /// </summary>
    Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredClosedAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Borra un lote de invitaciones aceptadas o revocadas vencidas de plazo, salvo la última, desde <paramref name="after"/>.
    /// </summary>
    Task<Result<RetentionBatch>> PurgeClosedAsync(RetentionCursor? after, CancellationToken cancellationToken);

    /// <summary>
    /// Borra la que sigue a <paramref name="after"/> entre las que vencieron sin aceptarse hace más del plazo, y termina la membresía
    /// de quien no entró, como al revocarla. Va de a una: cada una toma los locks de su destino y avisa a los módulos.
    /// </summary>
    Task<Result<RetentionBatch>> PurgeExpiredAsync(RetentionCursor? after, CancellationToken cancellationToken);
}
