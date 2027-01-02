using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El sondeo previo evita abrir archivos sin cupo. El bloqueo y la segunda lectura son los que deciden el alta.</summary>
internal sealed class HelpdeskSubmissionGuard(ILoginMethodRepository accounts, IUserStatusReader users, IHelpdeskSettingsReader settings,
    IHelpdeskRequestRepository requests, TimeProvider clock, HelpdeskClassificationAvailability? classification = null)
{
    internal Task<HelpdeskSettingsResponse?> SettingsAsync(CancellationToken ct) => settings.FindAsync(ct);

    internal Task<bool> CanClassifyAsync(HelpdeskSettingsResponse? limits, CancellationToken ct) =>
        classification?.AvailableAsync(limits, ct) ?? Task.FromResult(false);

    internal async Task<Error?> LockAccountAsync(Guid userId, CancellationToken ct)
    {
        // El editor de membresía y la baja de cuenta adquieren primero este mismo bloqueo por persona.
        await accounts.LockUserAsync(userId, ct);
        var identity = await users.LockDeletionStatesAsync([userId], ct);
        if (identity.IsFailure) return identity.Error;
        return identity.Value is [{ HasDeletionStarted: false } account] && account.UserId == userId
            ? null : HelpdeskAccessGuard.Forbidden;
    }

    internal async Task<(DateTime NowUtc, HelpdeskSettingsResponse? Limits, Error? Exceeded)> CheckLimitAsync(
        Guid actorId, bool credential, CancellationToken ct)
    {
        var limits = await SettingsAsync(ct);
        var limit = limits?.RequestsPerHour ?? HelpdeskSettingsLimits.DefaultRequestsPerHour;
        var nowUtc = StoredInstant.Truncate(clock.GetUtcNow().UtcDateTime);
        var afterUtc = nowUtc.AddHours(-1);
        var limitingUtc = credential
            ? await requests.FindCredentialLimitAsync(actorId, afterUtc, limit, ct)
            : await requests.FindLimitingRequestAsync(actorId, afterUtc, limit, ct);
        return (nowUtc, limits, limitingUtc is { } atUtc
            ? HelpdeskRequestErrors.HourlyLimitReached((int)Math.Ceiling((atUtc.AddHours(1) - nowUtc).TotalSeconds)) : null);
    }
}
