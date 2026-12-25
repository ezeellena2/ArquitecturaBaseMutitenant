using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity.Deletion;

/// <summary>
/// Los del núcleo que actúan en el espacio personal o en lo global: no bloquean ni cambian datos de tenant durante la gracia, y ninguno
/// declara organizaciones. Uno que limpie algo adentro de una organización implementa el contrato sin esta base.
/// </summary>
internal abstract class AccountDeletionParticipant : IAccountDeletionParticipant
{
    public virtual Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Error>>([]);
    public virtual Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
    public virtual Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
    public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);
    public abstract Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct);
}
