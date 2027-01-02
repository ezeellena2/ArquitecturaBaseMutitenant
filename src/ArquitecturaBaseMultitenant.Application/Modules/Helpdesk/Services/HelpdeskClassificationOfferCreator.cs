using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Arma la autorización de un pedido a nombre de Plataforma. El operador que guardó la clave queda como referencia
/// contable del gasto: no se actúa con su sesión ni con sus permisos.
/// </summary>
internal sealed class HelpdeskClassificationOfferCreator(HelpdeskClassificationTermsResolver terms,
    IHelpdeskSettingsReader settings, IPlatformClassificationOfferService offers, OpenRouterClassificationTariff tariff,
    TimeProvider clock)
{
    // Cubre la lectura de Jira y el minuto de espera del clasificador. Después, el pedido ya no se clasifica.
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const string Channel = "helpdesk";

    internal async Task<bool> CreateAsync(HelpdeskTicketTarget target, int revision, CancellationToken ct)
    {
        HelpdeskClassificationTerms? current;
        try
        {
            current = await terms.ResolveAsync((await settings.FindAsync(ct))?.Version, ct);
        }
        catch (ConcurrencyConflictException)
        {
            return false;
        }

        return current is not null && (await offers.IssueAsync(Build(target, revision, current), ct)) is { IsSuccess: true, Value: true };
    }

    private PlatformClassificationOfferRow Build(HelpdeskTicketTarget target, int revision, HelpdeskClassificationTerms current)
    {
        var route = tariff.Route;
        var now = StoredInstant.Truncate(clock.GetUtcNow().UtcDateTime);
        var until = now + Lifetime;
        var attempt = Guid.CreateVersion7();
        var actor = new OpenRouterUsageActor(current.OperatorId, Access.Platform, null, null, Channel);
        var account = new OpenRouterUsageAccount(null, OpenRouterOwner.Platform);
        var request = new OpenRouterUsageRequest(PlatformClassificationAuthorization.Purpose, route.Model, account.Owner,
            new(target.OrganizationId, target.RequestId, attempt, current.Monthly, current.Daily));
        var connection = new OpenRouterUsageConnection(PlatformOpenRouterConnection.SingletonId, null, current.ConnectionVersion, true);
        var limits = new OpenRouterUsageLimits(account, actor.UserId, current.SettingsVersion, true, true);
        var binding = new OpenRouterUsageBinding(actor, request, account, connection.Id, connection.Version, limits.Version);
        var quote = new OpenRouterUsageQuote(target.RequestId, binding, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), current.Maximum, until, DateOnly.FromDateTime(now));
        return new(revision, new(actor, request, true, true, true, connection, limits),
            new(attempt, quote, now, until, true) { ClassificationRoute = route }, true);
    }
}
