using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;

/// <summary>Hooks de cuenta en la UoW llamadora; Execute recibe el alcance de cada paso.</summary>
public interface IAccountDeletionParticipant
{
    Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct);
    Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct);
    Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct);

    /// <summary>
    /// Las organizaciones donde este participante tiene algo de la cuenta sin que haya sido miembro. La baja entra solo a estas, a las
    /// de sus membresías, también las quitadas, y a las que la invitaron: lo que falte acá queda sin limpiar. Se pregunta en el
    /// alcance global, así que una tabla con RLS se consulta con su función de la base. Lo que solo puede dejar un miembro no se
    /// declara; quien devuelve una lista vacía escribe por qué.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct);

    Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct);
}
