using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Limpia <c>ProtectedOffer</c> de las sesiones de formularios procesadas o vencidas en cada organización (E14, §6.9 y B11),
/// también en las suspendidas o cerradas, con <see cref="TenantJobRunner"/>. Corre una vez por ciclo entre copias
/// (<see cref="ExclusiveCycle"/>) y drena por lotes cortos con <c>FOR UPDATE SKIP LOCKED</c>.
/// </summary>
internal sealed partial class WhatsAppFlowSessionCleanupWorker(
    TenantJobRunner tenants,
    IExclusiveSlots slots,
    TimeProvider clock,
    ILogger<WhatsAppFlowSessionCleanupWorker> logger) : PeriodicWorker(Period, clock, logger)
{
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);
    private readonly ExclusiveCycle _cycle = new(slots, "whatsapp-flow-session-cleanup", 0x5741_464C_5743_4C4EUL, Period, clock);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await _cycle.ReleaseAsync();
    }

    internal Task<bool> RunCycleAsync(CancellationToken ct) =>
        _cycle.TryRunAsync(async token => (await CleanAllAsync(token)).Completed, ct);

    internal async Task<int> RunOnceAsync(CancellationToken ct) => (await CleanAllAsync(ct)).Cleared;

    private async Task<(int Cleared, bool Completed)> CleanAllAsync(CancellationToken ct)
    {
        var cleared = 0;
        var completed = true;
        await tenants.RunBusinessesAsync(async (provider, token) =>
        {
            var service = provider.GetRequiredService<IWhatsAppFlowReplyService>();
            while (!token.IsCancellationRequested)
            {
                var batch = await service.ClearExpiredOffersAsync(token);
                if (batch.IsFailure)
                {
                    LogFailed(Logger, batch.Error.Code);
                    completed = false;
                    break;
                }

                if (batch.Value == 0) break;
                cleared += batch.Value;
            }
        }, ct);
        if (cleared > 0) LogCleared(Logger, cleared);
        return (cleared, completed);
    }

    protected override Task RunIterationAsync(CancellationToken ct) => RunCycleAsync(ct);

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow session cleanup cleared {Count} expired offers.")]
    private static partial void LogCleared(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp Flow session cleanup failed: {Failure}.")]
    private static partial void LogFailed(ILogger logger, string failure);
}
