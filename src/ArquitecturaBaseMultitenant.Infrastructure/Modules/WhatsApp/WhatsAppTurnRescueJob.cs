using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// El rescate de los turnos del asistente, de las transcripciones y de las copias de avisos (ADR 0080 §4, KAN-705 y KAN-706),
/// cada 5 minutos, como el de las descargas (ADR 0076: ningún recurrente por minuto; lo normal lo despierta el productor o el
/// turno que vuelve a encolar). Por cada clase de ítem descubre en una sola
/// consulta (<c>SECURITY DEFINER</c>, KAN-456) las organizaciones con uno vencido hace más de <see cref="Grace"/>, entra con
/// <see cref="TenantJobRunner"/> solo a esas y les encola un turno solo si no tienen uno vigente: con la cola atrasada, la
/// organización que ya tiene su cadena en espera no suma otra.
/// </summary>
internal sealed class WhatsAppTurnRescueJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    TimeProvider clock) : IScheduledJob, ILocalDispatchRecovery
{
    internal static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);

    public static string Id => "whatsapp.turn-rescue";

    public static string Cron => "*/5 * * * *";

    public Task RunAsync(CancellationToken cancellationToken) => RunOnceAsync(cancellationToken);

    internal Task RunOnceAsync(CancellationToken ct) => RescueDueAsync(clock.GetUtcNow().UtcDateTime - Grace, ct);

    // El histórico puede incluir una reserva futura sin aviso. El consumidor respeta la fecha de cada fila.
    Task ILocalDispatchRecovery.RecoverAsync(CancellationToken ct) => RescueDueAsync(null, ct);

    private async Task RescueDueAsync(DateTime? dueBeforeUtc, CancellationToken ct)
    {
        await RescueAsync(WhatsAppTurnItemKind.AssistantBurst,
            (provider, token) => provider.GetRequiredService<IWhatsAppAssistantTurnService>().ResumeTurnAsync(token), dueBeforeUtc, ct);
        await RescueAsync(WhatsAppTurnItemKind.Transcription,
            (provider, token) => provider.GetRequiredService<IWhatsAppChatAudioService>().ResumeTurnAsync(token), dueBeforeUtc, ct);
        await RescueAsync(WhatsAppTurnItemKind.NoticeCopy,
            (provider, token) => provider.GetRequiredService<IWhatsAppFormActionMirrorService>().ResumeTurnAsync(token), dueBeforeUtc, ct);
    }

    private async Task RescueAsync(WhatsAppTurnItemKind kind, Func<IServiceProvider, CancellationToken, Task<Result>> resume,
        DateTime? dueBeforeUtc, CancellationToken ct)
    {
        IReadOnlyList<Guid> due;
        await using (var listing = scopes.CreateAsyncScope())
        {
            due = await listing.ServiceProvider.GetRequiredService<IWhatsAppTurnReader>()
                .ListOrganizationsWithDueItemsAsync(kind, dueBeforeUtc ?? DateTimeOffset.MaxValue.UtcDateTime, ct);
        }

        if (dueBeforeUtc is null)
        {
            foreach (var id in due) await tenants.RunForTenantAsync(id, resume, ct);
        }
        else if (due.Count > 0) await tenants.RunAsync(due, resume, ct);
    }
}
