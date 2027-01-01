using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Vínculo vigente del pedido con la autorización de Plataforma, sin abrir la conexión ni tomar fondos.</summary>
internal sealed class PlatformClassificationResolver(IPlatformClassificationStore store, TimeProvider clock)
    : IPlatformClassificationReader
{
    public async Task<PlatformClassificationRow?> FindAsync(Guid organizationId, Guid requestId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (organizationId == Guid.Empty || requestId == Guid.Empty) return null;
        var row = await store.ReadAsync(organizationId, requestId, ct);
        ct.ThrowIfCancellationRequested();
        if (row?.Binding.Request.Classification is not { } grant || grant.OrganizationId != organizationId
            || grant.RequestId != requestId) return null;

        var attempt = new OpenRouterUsageAttempt(requestId, grant.AuthorizationId, row.Binding);
        return Matches(attempt, row) && Authorized(attempt, row.Ledger, clock.GetUtcNow().UtcDateTime)
            ? new(row.Binding) : null;
    }

    internal static bool Matches(OpenRouterUsageAttempt attempt, PlatformClassificationStorage? row)
    {
        var binding = attempt.Binding;
        return row is not null && row.Binding == binding
            && binding.Request.Classification is { } grant
            && grant.RequestId == attempt.OperationId && grant.AuthorizationId == attempt.AttemptId
            && OpenRouterUsagePolicy.ValidClassification(binding.Request, binding.Account, binding.ConnectionId)
            && row.Ledger.Budget.Account == binding.Account
            && row.Ledger.Budget.Purpose == PlatformClassificationAuthorization.Purpose
            && (row.Ledger.Entry is not { } entry || entry.Attempt == attempt && entry.Quote.Binding == binding
                && entry.Quote.OperationId == attempt.OperationId && entry.Reservation.Binding == binding
                && entry.Reservation.OperationId == attempt.OperationId);
    }

    internal static bool Authorized(OpenRouterUsageAttempt attempt, OpenRouterUsageLedger ledger, DateTime nowUtc)
    {
        if (ledger.Current is not { } current || attempt.Binding.Request.Classification is not { } grant
            || ledger.Budget.Daily is not { } day || !day.Limit.Equals(grant.DailyClassificationBudget)
            || !ledger.Budget.Limit.Equals(grant.MonthlyClassificationBudget)) return false;
        if (ledger.Entry is not { } entry)
            return OpenRouterUsagePolicy.Revalidate(attempt.Binding, current).IsSuccess;

        // Una reserva válida reemplaza la disponibilidad libre, nunca el permiso del actor.
        var phase = entry.Reservation.ClaimedAttemptId.HasValue ? OpenRouterUsagePhase.Delivery : OpenRouterUsagePhase.Dispatch;
        return !entry.Released && entry.Quote.ExpiresAtUtc == entry.Reservation.ExpiresAtUtc
            && OpenRouterReservedUsagePolicy.Revalidate(attempt, phase, current, entry.Reservation, nowUtc).IsSuccess;
    }
}
