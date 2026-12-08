using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Limpia <c>ProtectedOffer</c> de las sesiones de formularios procesadas o vencidas en cada organización (E14, §6.9 y B11),
/// también en las suspendidas o cerradas, con <see cref="TenantJobRunner"/>, drenando por lotes cortos con
/// <c>FOR UPDATE SKIP LOCKED</c> (KAN-417, ADR 0076 §5).
/// </summary>
internal sealed partial class WhatsAppFlowSessionCleanupJob(
    TenantJobRunner tenants,
    ILogger<WhatsAppFlowSessionCleanupJob> logger) : IScheduledJob
{
    public static string Id => "whatsapp.flow-session-cleanup";

    public static string Cron => "50 * * * *";

    public Task RunAsync(CancellationToken ct) => RunOnceAsync(ct);

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var cleared = 0;
        await tenants.RunBusinessesAsync(async (provider, token) =>
        {
            var service = provider.GetRequiredService<IWhatsAppFlowReplyService>();
            while (!token.IsCancellationRequested)
            {
                var batch = await service.ClearExpiredOffersAsync(token);
                if (batch.IsFailure)
                {
                    LogFailed(logger, batch.Error.Code);
                    break;
                }

                if (batch.Value == 0) break;
                cleared += batch.Value;
            }
        }, ct);
        if (cleared > 0) LogCleared(logger, cleared);
        return cleared;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow session cleanup cleared {Count} expired offers.")]
    private static partial void LogCleared(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp Flow session cleanup failed: {Failure}.")]
    private static partial void LogFailed(ILogger logger, string failure);
}
