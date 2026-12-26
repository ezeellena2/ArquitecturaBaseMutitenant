using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Lo que la baja de una cuenta borra del Asistente: corta sus consultas en curso, cierra su gasto y lo deja sin nombre, y quita sus
/// conversaciones, sus audios y sus archivos.
/// </summary>
internal sealed class AssistantAccountDeletionParticipant(IAssistantAccountDeletionCleanupRepository cleanup, ITenantContext tenant,
    AssistantSnapshotRetentionWriter retention, IAssistantUsageFinalizer usage, AssistantAudioCleanupWriter audio,
    AssistantFileReleaseIssuer releases) : IAccountDeletionParticipant
{
    public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) => Task.FromResult<IReadOnlyList<Error>>([]);
    public async Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct)
    {
        cleanup.RequireTransaction();
        foreach (var work in await cleanup.ListActiveWorksAsync(context.UserId, ct)) work.RequestStop();
    }
    public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    public async Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
    {
        cleanup.RequireTransaction();
        // Technical recovery locks Work before finance; deletion keeps the same order.
        await cleanup.LockWorksAsync(context.UserId, context.TenantId, ct);
        if (context.TenantId is not null) await audio.RemoveAccountAsync(context.UserId, ct);
        await cleanup.LockFinanceAsync(context.UserId, context.TenantId, ct);
        var accountingIdentity = Guid.NewGuid();
        foreach (var operation in await cleanup.ListOpenFinancialOperationsAsync(context.UserId, context.TenantId, ct))
        {
            operation.MarkContentDeleted();
            var finalized = await usage.CompleteAsync(new AssistantFinancialBinding(operation.UserId, operation.Access, operation.ScopeTenantId), operation.Id, ct);
            if (finalized.IsFailure) throw new InvalidOperationException("An admitted financial operation could not be closed during deletion.");
            operation.Anonymize(accountingIdentity);
        }
        await cleanup.AnonymizeClosedFinancialOperationsAsync(context.UserId, context.TenantId, accountingIdentity, ct);
        await cleanup.RemoveWorksAsync(context.UserId, context.TenantId, ct);
        bool released;
        if (context.TenantId is { } tenantId)
        {
            if (tenant.RequiredTenantId != tenantId) throw new InvalidOperationException("Assistant deletion requires the caller's tenant scope.");
            released = await cleanup.RemovePrivateContentAsync(context.UserId, tenantId, context.NowUtc, ct);
        }
        else
        {
            if (tenant.TenantId is not null) throw new InvalidOperationException("Global assistant deletion requires the caller's global scope.");
            released = await cleanup.RemoveGlobalContentAsync(context.UserId, context.NowUtc, ct);
        }
        if (released) await releases.RequestAsync(ct);
        await retention.PurgeAccountAsync(context.UserId, ct);
    }

    // La consulta de otra persona puede citarla sin que sea miembro, por ejemplo como quien hizo un cambio del historial. Las consultas
    // propias de una organización, con su gasto y sus audios, son de un miembro.
    public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        cleanup.ListOrganizationIdsCitingAsync(userId, ct);
}
