using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>Worker transitorio de turnos hasta su retiro en B10: delega la corrida en <see cref="AssistantTurnRunner"/>.</summary>
internal sealed class AssistantTurnWorker(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<AssistantOptions> options,
    AiKeyRingReadiness keyRing,
    AssistantTurnRunner runner,
    ILogger<AssistantTurnWorker> logger) : PeriodicWorker(options.Value.WorkerInterval, clock, logger)
{
    protected override bool Enabled => options.Value.TurnWorkerEnabled;

    protected override async Task RunIterationAsync(CancellationToken stoppingToken)
    {
        if (!await keyRing.MatchesAsync(stoppingToken)) return;
        IReadOnlyList<AssistantTurnDiscovery> ready;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var reserved = await discovery.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>()
                .ReserveReadyAsync(stoppingToken);
            if (reserved.IsFailure) return;
            ready = reserved.Value;
        }

        await Parallel.ForEachAsync(
            ready,
            new ParallelOptions { MaxDegreeOfParallelism = AssistantTechnicalLimits.TurnsPerCopy, CancellationToken = stoppingToken },
            async (candidate, ct) =>
            {
                try { await runner.ProcessCandidateAsync(candidate, ct); }
                catch (Exception exception) when (!ct.IsCancellationRequested) { ExceptionLog.Write(logger, "AssistantTurn", exception); }
            });
    }
}
