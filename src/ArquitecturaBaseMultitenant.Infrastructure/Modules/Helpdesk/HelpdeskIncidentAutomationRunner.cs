using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Una unidad de trabajo nueva por incidente. Se compone solo si la instalación habilitó la salida de fallas.</summary>
internal sealed class HelpdeskIncidentAutomationRunner(HelpdeskIncidentAutomationReader reader, TenantJobRunner runner,
    HelpdeskAvailability availability, TimeProvider clock, ILogger<HelpdeskIncidentAutomationRunner> logger) : IHelpdeskIncidentAutomation
{
    private const int PageSize = 50;

    public async Task<bool> AfterCommitAsync(HelpdeskFailureKey key, CancellationToken ct)
    {
        if (!availability.IsEnabled || await reader.FindAsync(key, ct) is not { } id) return false;
        return await DispatchAsync(new(key.OrganizationId, id), ct);
    }

    public Task<Result<int>> ReportAsync(IReadOnlyList<HelpdeskTicketChange> changes, CancellationToken ct) =>
        runner.RunInScopeAsync(null, (services, token) =>
            services.GetRequiredService<IHelpdeskIncidentDispatchService>().ReportAsync(changes, token), ct);

    public async Task<ScheduledJobResult> ReconcileAsync(CancellationToken ct)
    {
        var progress = new CleanupProgress();
        if (!availability.IsEnabled)
        {
            progress.Failures++;
            return progress.Finish(completed: true);
        }
        var organizations = await reader.OrganizationsAsync(ct);
        var completed = await CleanupDrain.RunScheduledAsync(clock, [.. organizations.Select(id => Lane(id, progress))],
            progress, logger, HelpdeskDailyJob.Id, ct);
        return progress.Finish(completed);
    }

    // Una falla por vuelta: el tiempo se mira entre una y otra, y cada organización tiene su turno.
    private CleanupLane Lane(Guid? organizationId, CleanupProgress progress)
    {
        var page = new Queue<HelpdeskIncidentTarget>();
        Guid? after = Guid.Empty;
        return async ct =>
        {
            if (page.Count == 0 && after is { } position)
            {
                var batch = await reader.PageAsync(organizationId, position, PageSize, ct);
                foreach (var item in batch) page.Enqueue(item);
                after = batch.Length < PageSize ? null : batch[^1].RequestId;
            }
            if (!page.TryDequeue(out var target)) return false;
            try
            {
                if (!await DispatchAsync(target, ct)) progress.Failures++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                ExceptionLog.Write(logger, nameof(HelpdeskIncidentAutomationRunner), exception);
                progress.Failures++;
            }
            return page.Count > 0 || after is not null;
        };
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
