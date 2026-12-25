using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Trabajo recurrente de Hangfire que reintenta alertas de presupuesto del Asistente pendientes de destinatario
/// (KAN-415, ADR 0076 §5).
/// </summary>
internal sealed partial class AssistantBudgetAlertJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AssistantBudgetAlertJob> logger) : IScheduledJob
{
    public static string Id => "assistant.budget-alerts";

    public static string Cron => "*/10 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        const int pageSize = 100;
        Guid? after = null;
        async Task<bool> PageAsync(CancellationToken token)
        {
            await using var scope = scopes.CreateAsyncScope();
            var pending = await scope.ServiceProvider.GetRequiredService<IAssistantBudgetAlertRepository>()
                .ListPendingAsync(null, null, clock.GetUtcNow().UtcDateTime, after, pageSize, token);
            foreach (var id in pending)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    await using var item = scopes.CreateAsyncScope();
                    var result = await item.ServiceProvider.GetRequiredService<IAssistantBudgetAlertService>()
                        .ConsumeAsync(new(AssistantBudgetRecheck.Alert, id), token);
                    if (result.IsFailure) LogPending(logger, id);
                }
                catch (Exception error) when (error is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    LogPending(logger, id);
                }
                after = id;
            }
            return pending.Count == pageSize;
        }
        if (!await CleanupDrain.RunAsync(clock, [PageAsync], ct)) LogPartial(logger);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Budget alert {AlertId} remains pending")]
    private static partial void LogPending(ILogger logger, Guid alertId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Budget reconciliation incomplete")]
    private static partial void LogPartial(ILogger logger);
}
