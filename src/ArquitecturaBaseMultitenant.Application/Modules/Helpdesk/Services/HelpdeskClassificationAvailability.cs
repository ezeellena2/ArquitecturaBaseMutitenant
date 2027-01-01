using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Solo anuncia disponibilidad previa. No consulta al proveedor ni expone la tarifa o el resultado.</summary>
internal sealed class HelpdeskClassificationAvailability(IOpenRouterConnectionRepository connections, TimeProvider clock,
    IHelpdeskClassificationSettingsRepository settings, OpenRouterClassificationRoute route, HelpdeskClassificationPublication publication)
{
    internal async Task<bool> AvailableAsync(HelpdeskSettingsResponse? limits, CancellationToken ct)
    {
        if (limits is not { Version: > 0 }
            || limits.Version != publication.SettingsVersion || route != publication.Route
            || publication.ConnectionVersion == 0 || publication.FromUtc.Kind != DateTimeKind.Utc
            || publication.UntilUtc.Kind != DateTimeKind.Utc) return false;
        try
        {
            var current = await settings.ReadAsync(limits.Version, ct);
            if (current is not { Daily.Amount: > 0, Monthly.Amount: > 0 }
                || !current.Daily.Currency.Equals(current.Currency) || !current.Monthly.Currency.Equals(current.Currency))
                return false;
            var (version, connection) = await connections.ReadAsync(ct);
            var now = clock.GetUtcNow().UtcDateTime;
            return version == publication.ConnectionVersion && connection is { LastTestSucceeded: true }
                && publication.FromUtc <= now && now < publication.UntilUtc;
        }
        catch (Exception ex) when (DatabaseFailure.IsTransient(ex) || ex is TimeoutException or ConcurrencyConflictException)
        {
            return false;
        }
    }
}
