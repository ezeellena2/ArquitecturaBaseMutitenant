using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Coordina las claves y períodos de una operación en la transacción del servicio de uso.</summary>
internal sealed class PlatformClassificationUsageWriter(IPlatformClassificationStore store, TimeProvider clock)
    : IOpenRouterUsageRepository
{
    public async Task<OpenRouterUsageLedger?> ReadAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        var row = await LoadAsync(attempt, false, ct);
        return row?.Ledger.Entry is not null
            && PlatformClassificationResolver.Authorized(attempt, row.Ledger, clock.GetUtcNow().UtcDateTime)
            ? row.Ledger : null;
    }

    public async Task<OpenRouterUsageLedger?> LockAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        var original = await LoadAsync(attempt, true, ct);
        if (original is null) return null;
        var previous = original.Ledger.Entry;
        var owner = await store.LockAttemptAsync(attempt.AttemptId, ct);
        if (owner != previous?.Attempt.OperationId) return null;

        // Las claves pertenecen a la cuenta de Plataforma. El origen no separa los topes.
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (previous is not null && previous.Quote.DayUtc is null) return null;
        var day = previous?.Quote.DayUtc ?? today;
        var month = new DateOnly(day.Year, day.Month, 1);
        await store.LockQuotaAsync(original.Binding.Actor.UserId, day, ct);
        await store.LockMonthAsync(month, ct);
        await store.LockDayAsync(day, ct);

        var locked = await LoadAsync(attempt, false, ct);
        if (locked is null || locked.Ledger.Entry != previous || locked.Ledger.Budget.MonthUtc != month
            || locked.Ledger.Budget.Daily?.DayUtc != day) return null;
        var ledger = locked.Ledger;
        var now = clock.GetUtcNow().UtcDateTime;
        if (PlatformClassificationResolver.Authorized(attempt, ledger, now)) return ledger;

        // La baja o el vencimiento impiden usar la tarifa. Solo queda ajustar el asiento original.
        return previous is not null && locked.CanReconcile ? ledger with { Current = null, Tariff = null } : null;
    }

    public async Task<OpenRouterReceiptReading?> LockReceiptAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var candidate = await store.FindReceiptAsync(attempt.OperationId, attempt.AttemptId, ct);
        if (candidate is not { Authorized: true, Final: true } || candidate.Receipt.Attempt != attempt
            || string.IsNullOrWhiteSpace(candidate.Receipt.Reference)) return null;

        var owner = await store.LockReferenceAsync(candidate.Receipt.Reference, ct);
        var locked = await LoadAsync(attempt, false, ct);
        if (locked is not { CanReconcile: true, Ledger.Entry: { Released: false } entry }
            || entry.Reservation.ClaimedAttemptId != attempt.AttemptId || entry.Quote != candidate.Quote
            || owner != entry.Receipt?.Attempt.OperationId
            || entry.Receipt is not null && entry.Receipt != candidate.Receipt) return null;

        var current = await store.FindReceiptAsync(attempt.OperationId, attempt.AttemptId, ct);
        ct.ThrowIfCancellationRequested();
        return current == candidate ? current : null;
    }

    public void Set(OpenRouterUsageEntry entry, OpenRouterUsageBudget budget)
    {
        var quota = entry.Released ? PlatformClassificationQuota.Release
            : entry.Reservation.ClaimedAttemptId is null ? PlatformClassificationQuota.Hold
            : PlatformClassificationQuota.Unchanged;
        store.Set(entry, budget, quota);
    }

    private async Task<PlatformClassificationStorage?> LoadAsync(OpenRouterUsageAttempt attempt, bool lockOperation,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (attempt.OperationId == Guid.Empty || attempt.AttemptId == Guid.Empty
            || attempt.Binding.Request.Classification is not { } grant || grant.OrganizationId == Guid.Empty
            || grant.RequestId != attempt.OperationId || grant.AuthorizationId != attempt.AttemptId) return null;
        var row = lockOperation
            ? await store.LockOperationAsync(grant.OrganizationId, grant.RequestId, ct)
            : await store.ReadAsync(grant.OrganizationId, grant.RequestId, ct);
        ct.ThrowIfCancellationRequested();
        return PlatformClassificationResolver.Matches(attempt, row) ? row : null;
    }
}
