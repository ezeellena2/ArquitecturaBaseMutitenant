using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Al cumplir la baja, el pedido y sus capturas quedan en la organización sin el vínculo con la cuenta.</summary>
internal sealed class HelpdeskAccountDeletionParticipant(IHelpdeskAccountDeletionCleanupRepository cleanup,
    IHelpdeskMessageRepository messages, ITenantContext tenant, IHelpdeskTurnWriter turns, IHelpdeskChatRepository drafts)
    : IAccountDeletionParticipant
{
    public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Error>>([]);

    public Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;
    public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    // Solo deja un vínculo personal quien fue miembro. El proceso de baja incluye también las membresías retiradas.
    public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    public async Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.TenantId is null) await drafts.ForgetAsync(context.UserId, ct);
        if (context.TenantKind != TenantKind.Business) return;
        if (context.TenantId is not { } organization || tenant.RequiredTenantId != organization)
            throw Invariant.Broken("Support cleanup requires the account deletion organization scope.");

        var changed = await cleanup.ForgetAuthorAsync(context.UserId, ct);
        await messages.ForgetAuthorAsync(context.UserId, ct);
        if (changed) await turns.SendAsync(ct);
    }
}
