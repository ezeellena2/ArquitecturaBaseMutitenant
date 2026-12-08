using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Trabajo recurrente de Hangfire que reintenta alertas de presupuesto del Asistente pendientes de destinatario
/// (KAN-415, ADR 0076 §5).
/// </summary>
internal sealed class AssistantBudgetAlertJob(IServiceScopeFactory scopes) : IScheduledJob
{
    public static string Id => "assistant.budget-alerts";

    public static string Cron => "*/10 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var pending = await scope.ServiceProvider.GetRequiredService<IAssistantBudgetAlertRepository>().ListPendingAsync(ct);
        foreach (var id in pending)
        {
            await scope.ServiceProvider.GetRequiredService<IAssistantBudgetAlertService>().RetryAsync(id, ct);
        }
    }
}
