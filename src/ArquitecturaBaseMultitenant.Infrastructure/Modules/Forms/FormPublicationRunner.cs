using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// Ejecuta una publicación lista de <c>platform.FormPublicationWorks</c>: comprueba el anillo de claves, entra con
/// <c>ExecutionActor</c>, verifica que <c>forms</c> siga habilitado para la organización (ADR 0069 §5), reclama con
/// <c>FOR UPDATE SKIP LOCKED</c> y coordina la llamada a <see cref="IStructuredFormChannel"/> fuera de toda UoW con
/// renovación periódica del lease (KAN-427, ADR 0076 §4).
/// </summary>
internal sealed partial class FormPublicationRunner(
    IServiceScopeFactory scopes,
    IEnumerable<IKeyRingReadiness> keyRings,
    IOptions<FormsOptions> options,
    TimeProvider clock,
    ILogger<FormPublicationRunner> logger) : IFormPublicationRunner
{
    private static readonly TimeSpan FinalizationTimeout = TimeSpan.FromSeconds(15);

    public async Task RunAsync(Guid publicationId, CancellationToken ct)
    {
        foreach (var keyRing in keyRings)
        {
            if (!await keyRing.MatchesAsync(ct)) return;
        }

        FormPublicationWorkRow? candidate;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var repository = discovery.ServiceProvider.GetRequiredService<IFormPublicationRepository>();
            candidate = await repository.FindReadyAsync(publicationId, clock.GetUtcNow().UtcDateTime, ct);
        }

        if (candidate is null) return;

        await ProcessCandidateAsync(candidate, ct);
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

        // Fuera de toda UoW: llamada al canal estructurado, con el lease renovado mientras trabaja (§6.4, concurrencia.md).
        var channel = scope.ServiceProvider.GetRequiredService<IStructuredFormChannel>();
        using var leaseLost = new CancellationTokenSource();
        using var channelCall = CancellationTokenSource.CreateLinkedTokenSource(ct, leaseLost.Token);
        using var stopHeartbeat = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task<DateTime> heartbeat;
        using (ExecutionContext.SuppressFlow())
        {
            heartbeat = Task.Run(() => KeepLeaseAsync(revalidated.Value, execution, leaseLost, stopHeartbeat.Token, ct), CancellationToken.None);
        }

        StructuredPublicationResult outcome;
        DateTime leaseExpiresAtUtc;
        try
        {
            outcome = execution.IsCheckOnly
                ? await channel.GetPublicationAsync(execution.PublicationId, channelCall.Token)
                : await channel.PublishAsync(new StructuredPublicationRequest(execution.PublicationId, execution.Version!), channelCall.Token);
        }
        catch (OperationCanceledException) when (leaseLost.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            LogLeaseLost(logger, execution.PublicationId);
            return;
        }
        finally
        {
            await stopHeartbeat.CancelAsync();
            leaseExpiresAtUtc = await heartbeat;
        }

        if (leaseLost.IsCancellationRequested)
        {
            LogLeaseLost(logger, execution.PublicationId);
            return;
        }

        using var finalization = new CancellationTokenSource(FinalizationTimeout, clock);
        var completed = await service.CompleteAsync(execution.PublicationId, leaseExpiresAtUtc, outcome, finalization.Token);
        if (completed.IsFailure)
        {
            LogCompleteFailed(logger, execution.PublicationId, completed.Error.Code);
        }
        else if (!completed.Value)
        {
            LogLeaseLost(logger, execution.PublicationId);
        }
    }

    private async Task<DateTime> KeepLeaseAsync(ExecutionActor actor, FormPublicationExecution execution, CancellationTokenSource leaseLost,
        CancellationToken stop, CancellationToken ct)
    {
        var leaseExpiresAtUtc = execution.LeaseExpiresAtUtc;
        var interval = options.Value.PublicationLeaseDuration / 3;
        try
        {
            while (true)
            {
                await Task.Delay(interval, clock, stop);
                DateTime? renewed = null;
                var answered = false;
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    using var entered = scope.ServiceProvider.GetRequiredService<IExecutionActorScope>().Enter(actor);
                    var result = await scope.ServiceProvider.GetRequiredService<IFormPublicationService>()
                        .RenewLeaseAsync(execution.PublicationId, leaseExpiresAtUtc, ct);
                    answered = result.IsSuccess;
                    renewed = result.IsSuccess ? result.Value : null;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    ExceptionLog.Write(logger, nameof(FormPublicationRunner), exception);
                }

                if (renewed is { } next)
                {
                    leaseExpiresAtUtc = next;
                    continue;
                }

                if (answered || clock.GetUtcNow().UtcDateTime >= leaseExpiresAtUtc)
                {
                    await leaseLost.CancelAsync();
                    return leaseExpiresAtUtc;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return leaseExpiresAtUtc;
        }
    }

    private async Task RecoverInvalidActorAsync(FormPublicationWorkRow candidate)
    {
        if (candidate.Actor.TenantId is not { } tenantId) return;
        using var finalization = new CancellationTokenSource(FinalizationTimeout, clock);
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TenantJobRunner>().RunAsync(
            [tenantId],
            async (provider, ct) =>
            {
                var recovered = await provider.GetRequiredService<IFormPublicationService>().RecoverAsync(candidate.PublicationId, ct);
                if (recovered.IsFailure) LogCompleteFailed(logger, candidate.PublicationId, recovered.Error.Code);
            },
            finalization.Token);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form publication {PublicationId} lease lost; another copy takes it over.")]
    private static partial void LogLeaseLost(ILogger logger, Guid publicationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form publication {PublicationId} completion failed: {ErrorCode}.")]
    private static partial void LogCompleteFailed(ILogger logger, Guid publicationId, string errorCode);
}
