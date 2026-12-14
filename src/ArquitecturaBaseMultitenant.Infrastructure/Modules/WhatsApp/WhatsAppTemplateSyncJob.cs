using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Pasada diaria de respaldo (KAN-703): descubre primero lo pendiente y le pregunta a Meta solo por esas cuentas, una
/// plantilla en revisión, un borrado sin confirmar o una plantilla que falta; dentro del alcance de cada organización a la que
/// le falta alguna, la crea. Lo demás se sincroniza al cambiar (<c>SyncWhatsAppTemplates</c>). Conserva
/// <see cref="ExclusiveCycle"/> con la ranura <c>whatsapp-template-sync</c> tomada y liberada en cada corrida para no crear dos
/// veces en Meta mientras convive con una copia de la versión anterior (KAN-418, ADR 0060 y 0076 §5).
/// </summary>
internal sealed class WhatsAppTemplateSyncJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    IExclusiveSlots slots,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock,
    ILogger<WhatsAppTemplateSyncJob> logger) : IScheduledJob
{
    public static string Id => "whatsapp.template-sync";

    public static string Cron => "55 4 * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        if (!options.Value.ProcessInboundInBackground) return;
        _ = await RunCycleAsync(ct);
    }

    internal async Task<bool> RunCycleAsync(CancellationToken ct)
    {
        // 0064 §11: una copia con otro anillo no abre lo que guardaron las demás ni escribe lo que ellas no podrían abrir.
        if (!await keyRings.AllMatchAsync(ct)) return false;

        var cycle = new ExclusiveCycle(slots, "whatsapp-template-sync", 0x5741_544D_5359_4E43UL, TimeSpan.FromHours(1), clock);
        try
        {
            return await cycle.TryRunAsync(held => RunOnceAsync(held, ct), ct);
        }
        finally
        {
            await cycle.ReleaseAsync();
        }
    }

    internal Task RunOnceAsync(CancellationToken ct) => RunOnceAsync(ct, ct);

    /// <summary>
    /// Una vuelta. <paramref name="ct"/> se corta si el ciclo pierde su lugar (KAN-678) y frena entre una cuenta y la siguiente;
    /// <paramref name="creating"/> es el de la copia y es el único que reciben las plantillas que faltan: lo que Meta ya creó se
    /// guarda como propio, porque si se corta antes de guardarlo la vuelta siguiente lo importa como ajeno y nada lo recupera.
    /// </summary>
    internal async Task RunOnceAsync(CancellationToken ct, CancellationToken creating)
    {
        IReadOnlyList<WhatsAppTemplateAccountRow> accounts;
        IReadOnlyList<Guid> organizations;
        await using (var listing = scopes.CreateAsyncScope())
        {
            var channels = listing.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>();
            organizations = await channels.ListOrganizationsWithMissingTemplatesAsync(ct);
            accounts = await channels.ListPendingTemplateAccountsAsync(organizations, ct);
        }

        var synced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var account in accounts)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<IWhatsAppTemplateSyncService>()
                    .SyncAccountAsync(account, ct);
                if (result is { IsSuccess: true, Value: true }) synced.Add(account.WabaId);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                ExceptionLog.Write(logger, nameof(WhatsAppTemplateSyncJob), exception);
            }
        }

        if (synced.Count == 0) return;
        // Se vuelve a preguntar: confirmar un borrado pendiente puede haber destrabado una creación.
        await using (var listing = scopes.CreateAsyncScope())
            organizations = await listing.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>()
                .ListOrganizationsWithMissingTemplatesAsync(ct);
        if (organizations.Count == 0) return;
        await tenants.RunAsync(organizations, async (provider, token) =>
        {
            var orgAccounts = await provider.GetRequiredService<IWhatsAppChannelReader>()
                .ListTemplateAccountsAsync(platform: false, token);
            var sync = provider.GetRequiredService<IWhatsAppTemplateSyncService>();
            foreach (var account in orgAccounts.Where(row => synced.Contains(row.WabaId)))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    await sync.SyncOrganizationMissingAsync(account, creating);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    ExceptionLog.Write(logger, nameof(WhatsAppTemplateSyncJob), exception);
                }
            }
        }, ct);
    }
}
