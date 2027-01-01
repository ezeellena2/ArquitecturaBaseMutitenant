using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>
/// Libro de clasificación exclusivo de Plataforma. Las claves ausentes comparten los mismos
/// bloqueos transaccionales que las existentes. Relee el saldo tras adquirir ambos períodos.
/// </summary>
internal sealed class PlatformClassificationStore(ApplicationDbContext db, IPlatformClassificationSource source,
    TimeProvider clock) : IPlatformClassificationStore
{
    private sealed record Pending(Guid Transaction, Guid Operation, uint Revision, PlatformClassificationOperation? Entry,
        PlatformClassificationPeriod? Monthly, PlatformClassificationPeriod? Daily);

    private Pending? pending;
    private DateOnly? lockedDay;

    public async Task<PlatformClassificationStorage?> LockOperationAsync(Guid organizationId, Guid requestId, CancellationToken ct)
    {
        pending = null;
        lockedDay = null;
        await db.AcquireAdvisoryLocksAsync([$"classification:operation:{requestId:N}"], ct);
        return await LoadAsync(organizationId, requestId, true, ct);
    }

    public async Task<Guid?> LockAttemptAsync(Guid authorizationId, CancellationToken ct)
    {
        await db.AcquireAdvisoryLocksAsync([$"classification:attempt:{authorizationId:N}"], ct);
        return await db.Set<PlatformClassificationOperation>().Where(row => row.AttemptId == authorizationId)
            .Select(row => (Guid?)row.OperationId).SingleOrDefaultAsync(ct);
    }

    public Task LockQuotaAsync(Guid userId, DateOnly dayUtc, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync([FormattableString.Invariant($"classification:actor:{userId:N}:{dayUtc.DayNumber}")], ct);

    public Task LockMonthAsync(DateOnly monthUtc, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync([FormattableString.Invariant($"classification:month:{monthUtc.DayNumber}")], ct);

    public async Task LockDayAsync(DateOnly dayUtc, CancellationToken ct)
    {
        await db.AcquireAdvisoryLocksAsync([FormattableString.Invariant($"classification:day:{dayUtc.DayNumber}")], ct);
        lockedDay = dayUtc;
    }

    public async Task<Guid?> LockReferenceAsync(string reference, CancellationToken ct)
    {
        await db.AcquireAdvisoryLocksAsync(["classification:receipt:" + reference], ct);
        return await db.Set<PlatformClassificationOperation>().Where(row => row.Reference == reference)
            .Select(row => (Guid?)row.OperationId).SingleOrDefaultAsync(ct);
    }

    public async Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct)
    {
        db.RequireTransaction();
        var receipt = await source.FindReceiptAsync(operationId, attemptId, ct);
        return receipt is not null && receipt.Receipt.Reference is { Length: <= TextLimits.Description } reference
            && !reference.Contains('\0') ? receipt : null;
    }

    public Task<PlatformClassificationStorage?> ReadAsync(Guid organizationId, Guid requestId, CancellationToken ct) =>
        LoadAsync(organizationId, requestId, false, ct);

    private async Task<PlatformClassificationStorage?> LoadAsync(Guid organizationId, Guid requestId, bool first,
        CancellationToken ct)
    {
        if (requestId == Guid.Empty || organizationId == Guid.Empty) return null;
        var operation = await db.Set<PlatformClassificationOperation>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.OperationId == requestId, ct);
        if (operation is not null && operation.OrganizationId != organizationId) return null;

        var origin = await source.ReadAsync(organizationId, requestId, ct);
        if (origin is not { Revision: > 0 }) return null;
        var transaction = db.Database.CurrentTransaction?.TransactionId;
        var locked = pending is { } previous && previous.Transaction == transaction && previous.Operation == requestId;
        if (locked && pending!.Revision != origin.Revision) return null;

        var entry = operation?.Restore();
        var binding = entry?.Attempt.Binding ?? origin.Tariff?.Quote.Binding;
        if (binding is null || Limits(binding, organizationId, requestId) is not { } limits) return null;
        var window = entry?.Quote.WindowId ?? origin.Tariff!.Quote.WindowId;
        if (await ReadPeriodsAsync(binding.Account, window, limits, entry, ct) is not { } result) return null;
        var (budget, m, d) = result;

        if (first || locked) pending = new(transaction!.Value, requestId, origin.Revision, operation, m, d);
        var valid = operation is null || origin.Revision == operation.Revision;
        return new(binding, new(budget, valid ? origin.Current : null, valid ? origin.Tariff : null, entry),
            origin.CanReconcile);
    }

    private static (Money Daily, Money Monthly)? Limits(OpenRouterUsageBinding binding, Guid organizationId, Guid requestId)
    {
        if (binding.Request.Classification is not
            {
                DailyClassificationBudget: { } daily,
                MonthlyClassificationBudget: { } monthly
            } grant
            || grant.OrganizationId != organizationId || grant.RequestId != requestId
            || !ValidBinding(binding)
            || !daily.Currency.Equals(monthly.Currency) || !Fits(daily) || !Fits(monthly)) return null;
        return (daily, monthly);
    }

    private async Task<(OpenRouterUsageBudget Budget, PlatformClassificationPeriod? Month, PlatformClassificationPeriod? Day)?>
        ReadPeriodsAsync(OpenRouterUsageAccount account, Guid window, (Money Daily, Money Monthly) limits,
            OpenRouterUsageEntry? entry, CancellationToken ct)
    {
        var (daily, monthly) = limits;
        var day = entry?.Quote.DayUtc ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var month = new DateOnly(day.Year, day.Month, 1);
        var periods = await db.Set<PlatformClassificationPeriod>().AsNoTracking()
            .Where(row => row.Monthly && row.StartUtc == month || !row.Monthly && row.StartUtc == day)
            .ToListAsync(ct);
        var currency = monthly.Currency;
        if (periods.Any(row => row.Currency != currency.Value)) return null;
        var m = periods.SingleOrDefault(row => row.Monthly);
        var d = periods.SingleOrDefault(row => !row.Monthly);
        if (entry is not null && (m is null || d is null)) return null;
        var budget = new OpenRouterUsageBudget(account, window, monthly, new(m?.Spent ?? 0, currency),
            new(m?.Held ?? 0, currency), PlatformClassificationAuthorization.Purpose,
            month, new(day, daily, new(d?.Spent ?? 0, currency), new(d?.Held ?? 0, currency)));
        return (budget, m, d);
    }

    private static bool ValidBinding(OpenRouterUsageBinding binding) =>
        binding.Request.Purpose == PlatformClassificationAuthorization.Purpose
        && binding.Request.Owner == OpenRouterOwner.Platform && binding.Actor.Access == Access.Platform
        && binding.Actor is { OrganizationId: null, PeriodId: null, Channel.Length: <= TextLimits.ShortName }
        && binding.Account is { Owner: OpenRouterOwner.Platform, OrganizationId: null }
        && binding.ConnectionId == PlatformOpenRouterConnection.SingletonId
        && binding.Request.Model is { Length: <= TextLimits.Description };

    private static bool Fits(Money limit) =>
        limit.Amount is > 0 and < 1_000_000_000_000m && limit.Round(12).Amount == limit.Amount;

    public void Set(OpenRouterUsageEntry entry, OpenRouterUsageBudget budget, PlatformClassificationQuota quota)
    {
        db.RequireTransaction();
        if (pending is not { } state || db.Database.CurrentTransaction!.TransactionId != state.Transaction
            || state.Operation != entry.Attempt.OperationId || budget.Daily is not { } daily
            || daily.DayUtc != lockedDay || entry.Quote.DayUtc != lockedDay || budget.MonthUtc != daily.MonthUtc
            || (state.Entry is null) != (quota == PlatformClassificationQuota.Hold)
            || entry.Released != (quota == PlatformClassificationQuota.Release))
            throw new InvalidOperationException("Classification operation not locked.");

        // El propio asiento ocupa el cupo de Plataforma mientras no se libere. No hay contador de organización.
        var operation = state.Entry is null
            ? db.Add(PlatformClassificationOperation.Reserve(entry, state.Revision)).Entity
            : Track(state.Entry, db.Set<PlatformClassificationOperation>().Local
                .SingleOrDefault(row => row.OperationId == state.Operation));
        operation.Apply(entry);
        if (quota != PlatformClassificationQuota.Unchanged || entry.Receipt is not null)
        {
            SavePeriod(state.Monthly, daily.MonthUtc, true, budget.Spent, budget.Held);
            SavePeriod(state.Daily, daily.DayUtc, false, daily.Spent, daily.Held);
        }
        pending = null;
    }

    private void SavePeriod(PlatformClassificationPeriod? previous, DateOnly start, bool monthly, Money spent, Money held)
    {
        var period = previous is null
            ? db.Add(PlatformClassificationPeriod.Create(start, monthly, spent.Currency)).Entity
            : Track(previous, db.Set<PlatformClassificationPeriod>().Local
                .SingleOrDefault(row => row.StartUtc == start && row.Monthly == monthly));
        period.Apply(spent, held);
    }

    // Una segunda transacción en el mismo alcance debe partir de los valores releídos bajo bloqueo.
    private T Track<T>(T current, T? tracked) where T : class
    {
        if (tracked is null) return db.Attach(current).Entity;
        var entry = db.Entry(tracked);
        entry.OriginalValues.SetValues(current);
        entry.CurrentValues.SetValues(current);
        return tracked;
    }
}
