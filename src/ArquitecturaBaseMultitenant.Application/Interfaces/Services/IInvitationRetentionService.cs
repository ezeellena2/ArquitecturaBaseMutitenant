using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// ADR 0062: la retención de las invitaciones de la organización activa. La llama un trabajo de fondo con
/// <c>TenantJobRunner</c>, una organización por vez y un paso por vez. Cada borrado va en su transacción.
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
    /// La página que sigue a <paramref name="after"/> de las que vencieron sin aceptarse hace más del plazo, sin las de quien un módulo
    /// pide conservar porque le guarda datos. El trabajo la guarda y purga cada una: así una corrida mira una sola vez las que quedan.
    /// </summary>
    Task<Result<ExpiredInvitationPage>> ListExpiredAsync(RetentionCursor? after, CancellationToken cancellationToken);

    /// <summary>
    /// Borra esa invitación y termina la membresía de quien no entró, como al revocarla. Va de a una: cada una toma los locks de su
    /// destino y de su persona, vuelve a mirar si hay que conservarla y avisa a los módulos. Falso si ya no había que borrarla.
    /// </summary>
    Task<Result<bool>> PurgeExpiredAsync(ExpiredInvitationRow invitation, CancellationToken cancellationToken);
}
