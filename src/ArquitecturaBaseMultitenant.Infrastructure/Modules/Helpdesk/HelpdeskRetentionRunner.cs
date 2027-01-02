using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>
/// Entra solo en organizaciones con vencimientos, de a un lote por turno. La que falla se anota y no frena a las demás.
/// La limpieza no depende de la habilitación del módulo.
/// </summary>
internal sealed partial class HelpdeskRetentionRunner(TenantJobRunner tenants, TimeProvider clock,
    ILogger<HelpdeskRetentionRunner> logger) : IHelpdeskRetention
{
    private const int PageSize = 50;

    /// <summary>Un lote desde la posición indicada. Devuelve desde dónde seguir o nulo al terminar.</summary>
    private delegate Task<Result<Guid?>> Batch(IServiceProvider services, Guid after, CancellationToken ct);

    public async Task<ScheduledJobResult> RunAsync(bool reconciled, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await tenants.RunInScopeAsync(null,
            (services, token) => services.GetRequiredService<IHelpdeskSettingsReader>().FindAsync(token), ct);
        var window = HelpdeskRetentionWindow.From(settings, now, reconciled);
        var expiredVideo = now - HelpdeskVideoGrant.Retention;
        var progress = new CleanupProgress();

        Batch incidents = (services, after, token) =>
            services.GetRequiredService<IHelpdeskRetentionService>().CleanIncidentsAsync(window, after, PageSize, token);
        CleanupLane[] lanes =
        [
            Platform(async (services, _, token) =>
                Next(await services.GetRequiredService<IHelpdeskRetentionBatchService>().DeleteChatStepsAsync(now, PageSize, token))),
            Platform(incidents),
            .. await DiscoverAsync(
                (services, after, token) => services.GetRequiredService<IHelpdeskVideoCleanupRepository>()
                    .ExpiredOrganizationsAsync(expiredVideo, after, PageSize, token),
                async (services, _, token) => Next(await services.GetRequiredService<IHelpdeskRetentionBatchService>()
                    .DeleteVideosAsync(expiredVideo, PageSize, token))),
            .. await DiscoverAsync(
                (services, after, token) => services.GetRequiredService<IHelpdeskRetentionRepository>()
                    .OrganizationsAsync(window, after, PageSize, token),
                (services, after, token) => services.GetRequiredService<IHelpdeskRetentionService>()
                    .CleanRequestsAsync(window, after, PageSize, token)),
            .. await DiscoverAsync(
                (services, after, token) => services.GetRequiredService<IHelpdeskIncidentProjectionRepository>()
                    .OrganizationsAsync(window, after, PageSize, token),
                incidents),
        ];
        var completed = await CleanupDrain.RunScheduledAsync(clock, lanes, progress, logger, HelpdeskDailyJob.Id, ct);
        return progress.Finish(completed);

        CleanupLane Platform(Batch batch)
        {
            var step = Step(batch, progress);
            return token => tenants.RunInScopeAsync(null, step, token);
        }

        Task<IReadOnlyList<CleanupLane>> DiscoverAsync(Func<IServiceProvider, Guid, CancellationToken, Task<Guid[]>> read, Batch batch) =>
            tenants.DiscoverLanesAsync(async (services, token) =>
            {
                var found = new List<Guid>();
                for (var page = await read(services, Guid.Empty, token); page.Length > 0;
                    page = page.Length < PageSize ? [] : await read(services, page[^1], token))
                    found.AddRange(page);
                return found;
            }, Step(batch, progress), ct);
    }

    // Lo borrado deja de aparecer, así que el lote siguiente vuelve a empezar.
    private static Result<Guid?> Next(Result<int> removed) =>
        removed.IsFailure ? removed.Error : Result.Success<Guid?>(removed.Value < PageSize ? null : Guid.Empty);

    private Func<IServiceProvider, CancellationToken, Task<bool>> Step(Batch batch, CleanupProgress progress)
    {
        var positions = new Dictionary<Guid, Guid>();
        return async (services, ct) =>
        {
            var organization = services.GetRequiredService<ITenantContext>().TenantId;
            if (organization is { } id
                && (await services.GetRequiredService<ITenantAvailability>().GetAsync(id, ct)).Rejection is not null) return false;
            var lane = organization ?? Guid.Empty;
            var result = await batch(services, positions.GetValueOrDefault(lane), ct);
            if (result.IsFailure)
            {
                LogFailed(logger, organization, result.Error.Code);
                return progress.StopFailed();
            }
            if (result.Value is not { } next) return false;
            positions[lane] = next;
            return true;
        };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Support cleanup failed for organization {OrganizationId} ({Code})")]
    private static partial void LogFailed(ILogger logger, Guid? organizationId, string code);
}
