using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Cada 15 minutos depreca en Meta los Flows cuya versión ya no se usa (E17, B11; ADR 0076 §5, KAN-421). Descubre en una sola
/// consulta las organizaciones con algún canal (también desconectado) y <c>whatsapp</c> vigente que tengan bindings vencidos
/// por revisar o reservar, y entra con <see cref="TenantJobRunner"/> únicamente a esas, sin <c>ExecutionActor</c>.
/// </summary>
internal sealed class WhatsAppFlowDeprecationJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock) : IScheduledJob
{
    /// <summary>Deprecaciones por organización y vuelta: el resto sale en la vuelta siguiente.</summary>
    private const int MaxDeprecationsPerRun = 20;

    /// <summary>
    /// Cuánto puede ocupar una organización la vuelta antes de dejar paso a las demás: con Meta lento, cada llamada puede tardar
    /// lo que su timeout. El turno que ya empezó termina igual.
    /// </summary>
    private static readonly TimeSpan OrganizationBudget = TimeSpan.FromMinutes(1);

    public static string Id => "whatsapp.flow-deprecation";

    public static string Cron => "*/15 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.ProcessInboundInBackground || !await keyRings.AllMatchAsync(cancellationToken)) return;
        await RunOnceAsync(cancellationToken);
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        var organizations = await ListDueAsync(ct);
        if (organizations.Count == 0) return;

        await tenants.RunAsync(organizations, async (provider, token) =>
        {
            var deprecation = provider.GetRequiredService<IWhatsAppFlowDeprecationService>();
            var started = clock.GetTimestamp();
            // Lo ya marcado se reserva aunque esta marca falle: son fases independientes, cada una con su UoW.
            for (Guid? after = null; await deprecation.MarkRetiredAsync(after, token) is { IsSuccess: true, Value: { } next };) after = next;
            var seen = new HashSet<Guid>();
            for (var turn = 0; turn < MaxDeprecationsPerRun && clock.GetElapsedTime(started) < OrganizationBudget; turn++)
            {
                var looked = seen.Count;
                if (await deprecation.ReserveAsync(seen, token) is { IsSuccess: true, Value: { } work }) _ = await deprecation.DeprecateAsync(work, token);
                else if (seen.Count == looked) break;
            }
        }, ct);
    }

    private async Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken ct)
    {
        await using var listing = scopes.CreateAsyncScope();
        return await listing.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>()
            .ListOrganizationIdsWithDueFlowDeprecationsAsync(clock.GetUtcNow().UtcDateTime, ct);
    }
}
