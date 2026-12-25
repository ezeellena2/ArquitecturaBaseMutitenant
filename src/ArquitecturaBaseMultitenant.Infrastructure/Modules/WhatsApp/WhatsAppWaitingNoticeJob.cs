using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Respaldo cada 15 minutos del correo «Chats esperando» (ADR 0076, KAN-472): descubre en una sola consulta qué organizaciones
/// activas tienen un aviso vencido o por rearmar, entra con <see cref="TenantJobRunner"/> únicamente a esas y consulta aparte si
/// Plataforma tiene trabajo pendiente antes de abrir su unidad de trabajo.
/// </summary>
internal sealed class WhatsAppWaitingNoticeJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock) : IScheduledJob
{
    public static string Id => "whatsapp.waiting-notice";

    public static string Cron => "*/15 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (options.Value.ProcessInboundInBackground && await keyRings.AllMatchAsync(cancellationToken))
            await RunOnceAsync(cancellationToken);
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        WhatsAppDueWaitingNoticesRow due;
        await using (var listing = scopes.CreateAsyncScope())
        {
            due = await listing.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>()
                .FindDueWaitingNoticeTargetsAsync(nowUtc, ct);
        }

        if (due.OrganizationIds.Count > 0)
        {
            await tenants.RunAsync(due.OrganizationIds, (provider, token) =>
                provider.GetRequiredService<IWhatsAppWaitingNoticeService>().NotifyOrganizationAsync(signal: null, token), ct);
        }

        if (due.PlatformDue)
        {
            await using var platform = scopes.CreateAsyncScope();
            await platform.ServiceProvider.GetRequiredService<IWhatsAppWaitingNoticeService>().NotifyPlatformAsync(signal: null, ct);
        }
    }
}
