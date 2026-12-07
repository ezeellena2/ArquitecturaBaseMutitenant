using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Cada minuto depreca en Meta los Flows cuya versión ya no se usa (E17, B11). Recorre las organizaciones con algún número, también
/// desconectado, porque sus Flows siguen publicados en su WABA, y en cada una marca los retirados y después reserva y depreca de a uno,
/// con un tope por vuelta. Entra por organización con <see cref="TenantJobRunner"/>, que aísla la falla de cada una, y sin
/// <c>ExecutionActor</c>: deprecar no depende de los permisos de una persona. El servicio salta la organización con el módulo apagado
/// (0069). Varias copias pueden correrlo a la vez: la reserva toma el binding con su turno, así Meta recibe un solo pedido. Como la cola
/// de entrada, se apaga cuando la instalación no procesa en segundo plano (las pruebas lo corren a mano).
/// </summary>
internal sealed class WhatsAppFlowDeprecationWorker(IServiceScopeFactory scopes, TenantJobRunner tenants, IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings, TimeProvider clock,
    ILogger<WhatsAppFlowDeprecationWorker> logger) : PeriodicWorker(TimeSpan.FromMinutes(1), clock, logger)
{
    /// <summary>Deprecaciones por organización y vuelta: el resto sale en la vuelta siguiente.</summary>
    private const int MaxDeprecationsPerRun = 20;

    /// <summary>
    /// Cuánto puede ocupar una organización la vuelta antes de dejar paso a las demás: con Meta lento, cada llamada puede tardar lo que
    /// su timeout. El turno que ya empezó termina igual.
    /// </summary>
    private static readonly TimeSpan OrganizationBudget = TimeSpan.FromMinutes(1);

    protected override bool Enabled => options.Value.ProcessInboundInBackground;

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> organizations;
        await using (var listing = scopes.CreateAsyncScope())
            organizations = await listing.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListOrganizationIdsWithNumbersAsync(ct);
        await tenants.RunAsync(organizations, async (provider, token) =>
        {
            var deprecation = provider.GetRequiredService<IWhatsAppFlowDeprecationService>();
            var started = Clock.GetTimestamp();
            // Lo ya marcado se reserva aunque esta marca falle: son fases independientes, cada una con su UoW.
            _ = await deprecation.MarkRetiredAsync(token);
            for (var turn = 0; turn < MaxDeprecationsPerRun && Clock.GetElapsedTime(started) < OrganizationBudget; turn++)
            {
                if ((await deprecation.ReserveAsync(token)) is not { IsSuccess: true, Value: { } work }) break;
                _ = await deprecation.DeprecateAsync(work, token);
            }
        }, ct);
    }

    protected override async Task RunIterationAsync(CancellationToken ct)
    {
        // 0064 §11: una copia con otro anillo no abre el token de la WABA que guardaron las demás, y lo que tomara gastaría sus intentos.
        foreach (var keyRing in keyRings) if (!await keyRing.MatchesAsync(ct)) return;
        await RunOnceAsync(ct);
    }
}
