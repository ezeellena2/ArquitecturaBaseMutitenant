using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Consume una captura en un ámbito nuevo. El registro y el arranque del lector son independientes.</summary>
internal sealed class HelpdeskFailurePump(HelpdeskFailureQueue queue, TenantJobRunner runner)
{
    internal async Task ProcessNextAsync(CancellationToken ct)
    {
        while (await queue.WaitToReadAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (!queue.TryRead(out var failure)) continue;
            await DispatchAsync(failure, ct);
            return;
        }
    }

    private async Task DispatchAsync(HelpdeskFailure failure, CancellationToken ct)
    {
        using var suppression = queue.Suppress();
        try
        {
            var organization = failure.Key.OrganizationId;
            if (organization == Guid.Empty || !await runner.RunInScopeAsync(organization,
                (services, token) => ConsumeAsync(services, failure, token), ct))
                queue.RecordDrop();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            queue.RecordDrop();
            throw;
        }
        catch (Exception)
        {
            // No volver a registrar la excepción ni reenviar una captura cuyo commit puede haber terminado.
            queue.RecordDrop();
        }
    }

    private static async Task<bool> ConsumeAsync(IServiceProvider services, HelpdeskFailure failure, CancellationToken ct)
    {
        if (failure.Key.OrganizationId is { } id)
        {
            var availability = await services.GetRequiredService<ITenantAvailability>().GetAsync(id, ct);
            if (availability.Rejection is not null) return false;
        }

        var result = await services.GetRequiredService<IHelpdeskFailureService>().ConsumeAsync(failure, ct);
        return result.IsSuccess && result.Value is HelpdeskFailureAction.Create
            or HelpdeskFailureAction.Count or HelpdeskFailureAction.Reopen;
    }
}
