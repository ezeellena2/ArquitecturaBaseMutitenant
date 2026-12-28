using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>La baja revoca los enlaces en el acto. La limpieza del archivo corre en el alcance global, incluso si la baja se cancela.</summary>
internal sealed class DataExportDeletionParticipant(IDataExportRepository exports, IMessageQueue queue)
    : IAccountDeletionParticipant
{
    public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Error>>([]);

    public async Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct)
    {
        foreach (var id in await exports.RevokeAsync(context.UserId, ct))
            await queue.SendAsync(new ExpireDataExport(id), ct);
    }

    public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    public Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct) =>
        context.TenantId is null ? exports.RemoveReleasedAsync(context.UserId, ct) : Task.CompletedTask;
}
