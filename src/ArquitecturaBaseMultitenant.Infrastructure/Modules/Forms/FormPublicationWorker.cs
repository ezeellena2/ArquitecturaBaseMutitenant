using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// Descubre publicaciones listas en <c>platform.FormPublicationWorks</c>, entra con <c>ExecutionActor</c>, comprueba que <c>forms</c>
/// siga habilitada para la organización (ADR 0069 §5) y coordina las fases de <see cref="IFormPublicationService"/> con las llamadas a
/// <see cref="IStructuredFormChannel"/> fuera de toda UoW (E14, §6.4 y B5).
/// </summary>
internal sealed partial class FormPublicationWorker(
    IServiceScopeFactory scopes,
    IEnumerable<IKeyRingReadiness> keyRings,
    IOptions<FormsOptions> options,
    TimeProvider clock,
    ILogger<FormPublicationWorker> logger) : PeriodicWorker(options.Value.PublicationWorkerInterval, clock, logger)
{
    private const int BatchSize = 10;
    private static readonly TimeSpan FinalizationTimeout = TimeSpan.FromSeconds(15);

    protected override bool Enabled => options.Value.PublicationWorkerEnabled;

    protected override async Task RunIterationAsync(CancellationToken stoppingToken)
    {
        // ADR 0064 §11: una copia cuyo anillo de claves no coincide no toma publicaciones.
        foreach (var keyRing in keyRings)
        {
            if (!await keyRing.MatchesAsync(stoppingToken)) return;
        }

        IReadOnlyList<FormPublicationWorkRow> ready;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var repository = discovery.ServiceProvider.GetRequiredService<IFormPublicationRepository>();
            ready = await repository.ListReadyAsync(Clock.GetUtcNow().UtcDateTime, BatchSize, stoppingToken);
        }

        foreach (var candidate in ready)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                await ProcessCandidateAsync(candidate, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                ExceptionLog.Write(Logger, nameof(FormPublicationWorker), exception);
            }
        }
    }

    private async Task ProcessCandidateAsync(FormPublicationWorkRow candidate, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var actors = scope.ServiceProvider.GetRequiredService<IExecutionActorFactory>();
        var revalidated = await actors.RevalidateAsync(candidate.Actor, ct);
        if (revalidated.IsFailure)
        {
            await RecoverInvalidActorAsync(candidate);
            return;
        }

        using var entered = scope.ServiceProvider.GetRequiredService<IExecutionActorScope>().Enter(revalidated.Value);

        // ADR 0069 §5: con forms apagada para esa organización, no la toma ni la pasa a Failed; al prenderla sigue donde estaba.
        var features = scope.ServiceProvider.GetRequiredService<IFeatureService>();
        if (!await features.IsEnabledAsync("forms", ct)) return;

        var service = scope.ServiceProvider.GetRequiredService<IFormPublicationService>();
        var claimed = await service.ClaimAsync(candidate.PublicationId, ct);
        if (claimed.IsFailure || claimed.Value is not { } execution) return;

        // Fuera de toda UoW: llamada al canal estructurado.
        var channel = scope.ServiceProvider.GetRequiredService<IStructuredFormChannel>();
        var outcome = execution.IsCheckOnly
            ? await channel.GetPublicationAsync(execution.PublicationId, ct)
            : await channel.PublishAsync(new StructuredPublicationRequest(execution.PublicationId, execution.Version!), ct);

        using var finalization = new CancellationTokenSource(FinalizationTimeout, Clock);
        var completed = await service.CompleteAsync(execution.PublicationId, outcome, finalization.Token);
        if (completed.IsFailure)
        {
            LogCompleteFailed(Logger, execution.PublicationId, completed.Error.Code);
        }
    }

    private async Task RecoverInvalidActorAsync(FormPublicationWorkRow candidate)
    {
        if (candidate.Actor.TenantId is not { } tenantId) return;
        using var finalization = new CancellationTokenSource(FinalizationTimeout, Clock);
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TenantJobRunner>().RunAsync(
            [tenantId],
            async (provider, ct) =>
            {
                var recovered = await provider.GetRequiredService<IFormPublicationService>().RecoverAsync(candidate.PublicationId, ct);
                if (recovered.IsFailure) LogCompleteFailed(Logger, candidate.PublicationId, recovered.Error.Code);
            },
            finalization.Token);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form publication {PublicationId} completion failed: {ErrorCode}.")]
    private static partial void LogCompleteFailed(ILogger logger, Guid publicationId, string errorCode);
}
