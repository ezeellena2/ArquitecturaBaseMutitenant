using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// El rescate de los turnos de descarga de los archivos del chat (ADR 0080 §4), cada 5 minutos: un turno se pierde si llega a
/// la cola de muertos, si su copia se cae, si la transacción que lo encolaba no se confirmó (su marca de turno vigente vence
/// sola) o si el productor encontró la marca de un turno que ya terminaba sin ver la fila nueva. Descubre en una sola consulta (<c>SECURITY DEFINER</c>, KAN-456) las organizaciones con un archivo vencido hace más
/// de <see cref="Grace"/>, entra con <see cref="TenantJobRunner"/> solo a esas y les encola un turno solo si no tienen uno
/// vigente (<see cref="Application.Interfaces.Integrations.Messaging.IOrganizationTurnQueue"/>): con la cola atrasada, la
/// organización que ya tiene su cadena en espera no suma otra. Plataforma se consulta aparte.
/// </summary>
internal sealed class WhatsAppChatMediaRescueJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    TimeProvider clock) : IScheduledJob, ILocalDispatchRecovery
{
    internal static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);

    public static string Id => "whatsapp.chat-media-rescue";

    public static string Cron => "*/5 * * * *";

    public Task RunAsync(CancellationToken cancellationToken) => RunOnceAsync(cancellationToken);

    internal Task RunOnceAsync(CancellationToken ct) => RescueDueAsync(clock.GetUtcNow().UtcDateTime - Grace, ct);

    // El histórico puede incluir una reserva futura sin aviso. El consumidor respeta la fecha de cada fila.
    Task ILocalDispatchRecovery.RecoverAsync(CancellationToken ct) => RescueDueAsync(null, ct);

    private async Task RescueDueAsync(DateTime? dueBeforeUtc, CancellationToken ct)
    {
        WhatsAppDueChatMediaTargetsRow due;
        await using (var listing = scopes.CreateAsyncScope())
        {
            due = await listing.ServiceProvider.GetRequiredService<IWhatsAppChatFileReader>()
                .FindDueChatMediaTargetsAsync(dueBeforeUtc ?? DateTimeOffset.MaxValue.UtcDateTime, ct);
        }

        static Task ResumeAsync(IServiceProvider provider, CancellationToken token) =>
            provider.GetRequiredService<IWhatsAppChatFileService>().ResumeTurnAsync(token);

        if (dueBeforeUtc is null)
        {
            foreach (var id in due.OrganizationIds) await tenants.RunForTenantAsync(id, ResumeAsync, ct);
        }
        else if (due.OrganizationIds.Count > 0) await tenants.RunAsync(due.OrganizationIds, ResumeAsync, ct);

        if (due.PlatformDue)
        {
            await using var platform = scopes.CreateAsyncScope();
            await platform.ServiceProvider.GetRequiredService<IWhatsAppChatFileService>().ResumeTurnAsync(ct);
        }
    }
}
