using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Pasada diaria de respaldo (KAN-703): descubre primero lo pendiente y le pregunta a Meta solo por esas cuentas, una
/// plantilla en revisión, un borrado sin confirmar o una plantilla que falta; dentro del alcance de cada organización a la que
/// le falta alguna, la crea. Lo demás se sincroniza al cambiar (<c>SyncWhatsAppTemplates</c>). Corre una sola vez entre copias por
/// el bloqueo de cada trabajo (ADR 0076 §5), y cada alta o baja reserva además su propia operación. Si la toma una copia que no puede
/// hacerla, le pasa cada cuenta pendiente a la cola, de donde la toma una habilitada.
/// </summary>
internal sealed partial class WhatsAppTemplateSyncJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    ILogger<WhatsAppTemplateSyncJob> logger) : IScheduledJob
{
    public static string Id => "whatsapp.template-sync";

    public static string Function => "whatsapp.templates";
    public static ResourceManager Texts => WhatsAppTexts.ResourceManager;
    public static string Cron => "55 4 * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        // 0064 §11: una copia con otro anillo no abre lo que guardaron las demás ni escribe lo que ellas no podrían abrir.
        var blocked = !options.Value.ProcessInboundInBackground ? "background processing is off in this copy"
            : await keyRings.AllMatchAsync(ct) ? null : "the key ring of this copy does not match";
        if (blocked is null) await RunOnceAsync(ct);
        else await HandOverAsync(blocked, ct);
    }

    internal Task RunOnceAsync(CancellationToken ct) => ForEachPendingAsync(async (account, provider, token) =>
    {
        var sync = provider.GetRequiredService<IWhatsAppTemplateSyncService>();
        var listed = await sync.SyncAccountAsync(account, token);
        if (listed.IsFailure || !listed.Value) return false;
        return (await sync.SyncOrganizationMissingAsync(account, token)).IsSuccess;
    }, ct);

    // Buscar lo pendiente y dejar el aviso no abre ninguna clave.
    private Task HandOverAsync(string reason, CancellationToken ct)
    {
        LogHandedOver(logger, reason);
        return ForEachPendingAsync(async (account, provider, token) => (await provider
            .GetRequiredService<IWhatsAppTemplateSyncTriggerService>().RequestAsync(account.ChannelId, token)).IsSuccess, ct);
    }

    private async Task ForEachPendingAsync(
        Func<WhatsAppTemplateAccountRow, IServiceProvider, CancellationToken, Task<bool>> work, CancellationToken ct)
    {
        IReadOnlyList<WhatsAppTemplateAccountRow> accounts;
        IReadOnlyList<Guid> organizations;
        await using (var listing = scopes.CreateAsyncScope())
        {
            var channels = listing.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>();
            organizations = await channels.ListOrganizationsWithMissingTemplatesAsync(ct);
            accounts = await channels.ListPendingTemplateAccountsAsync(organizations, ct);
        }

        var failed = 0;
        foreach (var account in accounts)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var completed = await tenants.RunInScopeAsync(account.OrganizationId, (provider, token) => work(account, provider, token), ct);
                if (!completed) failed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failed++;
                ExceptionLog.Write(logger, nameof(WhatsAppTemplateSyncJob), exception);
            }
        }
        if (failed > 0) LogPartial(logger, failed, accounts.Count);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp template sync partial: {Failed} of {Total} accounts incomplete")]
    private static partial void LogPartial(ILogger logger, int failed, int total);

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp template sync handed to the queue: {Reason}")]
    private static partial void LogHandedOver(ILogger logger, string reason);
}
