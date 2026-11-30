using System.Buffers.Binary;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Cada hora, una sola vez por ciclo entre todas las copias (<see cref="IExclusiveSlots"/>), trae de Meta el estado de las
/// plantillas de cada cuenta vigente en su propia transacción y, dentro del alcance de cada organización con números vigentes,
/// crea en Meta las plantillas propias que falten en sus cuentas activas. La copia que tomó el ciclo tampoco lo repite: lo
/// vuelve a correr otra solo si esta lo soltó porque falló o se apagó.
/// </summary>
internal sealed class WhatsAppTemplateSyncWorker(IServiceScopeFactory scopes, TenantJobRunner tenants, IExclusiveSlots slots,
    IOptions<WhatsAppOptions> options, IEnumerable<IKeyRingReadiness> keyRings, TimeProvider clock,
    ILogger<WhatsAppTemplateSyncWorker> logger) : PeriodicWorker(TimeSpan.FromHours(1), clock, logger)
{
    private const string SlotScope = "whatsapp-template-sync";
    private long? _heldCycle;
    private IAsyncDisposable? _cycleSlot;

    /// <summary>Como la cola de entrada: lo que llega de Meta se procesa en segundo plano salvo que la instalación lo apague (las pruebas lo corren a mano).</summary>
    protected override bool Enabled => options.Value.ProcessInboundInBackground;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await ReleaseCycleAsync();
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        IReadOnlyList<WhatsAppTemplateAccountRow> accounts;
        IReadOnlyList<Guid> organizations;
        await using (var listing = scopes.CreateAsyncScope())
        {
            var channels = listing.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>();
            accounts = await channels.ListAllTemplateAccountsAsync(ct);
            organizations = await channels.ListOrganizationIdsAsync(ct);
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
                ExceptionLog.Write(Logger, nameof(WhatsAppTemplateSyncWorker), exception);
            }
        }
        if (synced.Count == 0 || organizations.Count == 0) return;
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
                    await sync.SyncOrganizationMissingAsync(account, token);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    ExceptionLog.Write(Logger, nameof(WhatsAppTemplateSyncWorker), exception);
                }
            }
        }, ct);
    }

    internal async Task<bool> RunCycleAsync(CancellationToken ct)
    {
        // 0064 §11: una copia con otro anillo no abre lo que guardaron las demás ni escribe lo que ellas no podrían abrir.
        foreach (var keyRing in keyRings) if (!await keyRing.MatchesAsync(ct)) return false;
        if (!await TryAcquireCycleAsync(ct)) return false;
        try
        {
            await RunOnceAsync(ct);
            return true;
        }
        catch
        {
            await ReleaseCycleAsync();
            throw;
        }
    }

    protected override Task RunIterationAsync(CancellationToken ct) => RunCycleAsync(ct);

    private async Task<bool> TryAcquireCycleAsync(CancellationToken ct)
    {
        var cycle = Clock.GetUtcNow().UtcTicks / TimeSpan.TicksPerHour;
        // Esta copia ya corrió este ciclo y lo sigue teniendo.
        if (_cycleSlot is not null && _heldCycle == cycle) return false;
        await ReleaseCycleAsync();
        var slot = await slots.TryTakeAsync(SlotScope, CycleHolderId(cycle), ct);
        if (slot is null) return false;
        _heldCycle = cycle;
        _cycleSlot = slot;
        return true;
    }

    private async ValueTask ReleaseCycleAsync()
    {
        var slot = Interlocked.Exchange(ref _cycleSlot, null);
        _heldCycle = null;
        if (slot is not null) await slot.DisposeAsync();
    }

    private static Guid CycleHolderId(long cycle)
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, 0x5741_544D_5359_4E43UL);
        BinaryPrimitives.WriteInt64BigEndian(bytes[8..], cycle);
        return new Guid(bytes);
    }
}
