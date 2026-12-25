using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Idempotency;

/// <summary>
/// Purga los vínculos de idempotencia durable de la cuenta eliminada en cada alcance (<c>tenant</c>) y en el tramo global
/// (<c>platform</c>), dentro de la transacción del procesador de baja (ADR 0077 §3, KAN-457).
/// </summary>
internal sealed class DurableIdempotencyDeletionParticipant(
    IDurableIdempotencyRepository repository,
    ITenantContext tenantContext) : IAccountDeletionParticipant
{
    public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Error>>([]);

    public Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    public Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.TenantId != tenantContext.TenantId)
        {
            throw new InvalidOperationException("Account deletion participant requires a matching tenant scope.");
        }

        return repository.RemoveByOwnerAsync(context.UserId, ct);
    }

    // En una organización los deja un miembro o una credencial de integración; los de un operador quedan en Plataforma.
    public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);
}
