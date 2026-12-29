namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Retira la participación y la atribución personal dentro de la transacción que procesa la organización.</summary>
public interface IHelpdeskAccountDeletionCleanupRepository
{
    Task<bool> ForgetAuthorAsync(Guid userId, CancellationToken ct);
    Task RemoveParticipationAsync(Guid userId, Guid periodId, CancellationToken ct);
}
