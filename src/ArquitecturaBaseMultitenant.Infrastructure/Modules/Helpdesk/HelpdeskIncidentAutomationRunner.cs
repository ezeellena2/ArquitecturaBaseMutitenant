using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Una unidad de trabajo nueva por incidente. Se compone solo si la instalación habilitó la salida de fallas.</summary>
internal sealed class HelpdeskIncidentAutomationRunner(HelpdeskIncidentAutomationReader reader, TenantJobRunner runner,
    HelpdeskAvailability availability) : IHelpdeskIncidentAutomation
{
    private const int PageSize = 50;

    public async Task<bool> AfterCommitAsync(HelpdeskFailureKey key, CancellationToken ct)
    {
        if (!availability.IsEnabled || await reader.FindAsync(key, ct) is not { } id) return false;
        return await DispatchAsync(new(key.OrganizationId, id), ct);
    }

    public async Task<bool> ReconcileAsync(CancellationToken ct)
    {
        if (!availability.IsEnabled) return false;
        if (await reader.LastAsync(ct) is not { } through) return true;
        var after = Guid.Empty;
        var complete = true;
        while (after.CompareTo(through) < 0)
        {
            var batch = await reader.PageAsync(after, through, PageSize, ct);
            foreach (var target in batch)
            {
                ct.ThrowIfCancellationRequested();
                if (!await DispatchAsync(target, ct)) complete = false;
            }
            if (batch.Length < PageSize) break;
            after = batch[^1].RequestId;
        }
        return complete;
    }

    private Task<bool> DispatchAsync(HelpdeskIncidentTarget target, CancellationToken ct) =>
        runner.RunInScopeAsync(target.OrganizationId, async (services, token) =>
        {
            if (!target.IsValid) return false;
            if (target.OrganizationId is { } id
                && (await services.GetRequiredService<ITenantAvailability>().GetAsync(id, token)).Rejection is not null)
                return false;
            var step = services.GetRequiredService<IHelpdeskIncidentSyncStep>();
            var result = target.IsPlatform
                ? await step.ExecutePlatformAsync(target.RequestId, token)
                : await step.ExecuteAsync(target.RequestId, token);
            return result.IsSuccess;
        }, ct);
}
