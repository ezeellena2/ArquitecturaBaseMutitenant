using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Reserva el máximo, toma una sola vez y sustituye la reserva por el costo acreditado en el período original.</summary>
internal sealed class OpenRouterUsageService(IOpenRouterUsageRepository repository, IUnitOfWork work,
    OpenRouterConnectionResolver resolver, TimeProvider clock, ILogger<OpenRouterUsageService> logger,
    OpenRouterClassificationRoute? classificationRoute = null)
    : IOpenRouterUsageService, IOpenRouterReservedUsageSource
{
    async Task<(OpenRouterUsageScope? Current, OpenRouterUsageReservation? Reservation)> IOpenRouterReservedUsageSource.ReadAsync(
        OpenRouterUsageAttempt attempt, OpenRouterUsagePhase phase, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (attempt.OperationId == Guid.Empty || attempt.AttemptId == Guid.Empty
            || phase is not (OpenRouterUsagePhase.Dispatch or OpenRouterUsagePhase.Delivery or OpenRouterUsagePhase.Send)) return default;

        var ledger = await repository.ReadAsync(attempt, ct);
        ct.ThrowIfCancellationRequested();
        if (ledger?.Entry is not { } entry || CurrentQuote(ledger, attempt) != entry.Quote
            || !MatchesEntry(attempt, entry, ledger.Budget)
            || OpenRouterReservedUsagePolicy.Revalidate(attempt, phase, ledger.Current, entry.Reservation,
                clock.GetUtcNow().UtcDateTime).IsFailure) return default;

        // El cargo definitivo reemplaza al máximo retenido. Solo respalda la entrega del intento tomado.
        if (entry.Receipt is { } receipt)
        {
            if (phase != OpenRouterUsagePhase.Delivery || !ValidReceipt(entry, receipt)
                || !OpenRouterUsageBudgetPolicy.Posted(ledger.Budget, receipt.Amount)) return default;
        }
        else if (!OpenRouterUsageBudgetPolicy.Covers(ledger.Budget, entry.Quote.Maximum)) return default;

        return (ledger.Current, entry.Reservation);
    }

    public Task<Result> ReserveAsync(OpenRouterUsageAttempt attempt, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReserveOpenRouterUsage", () =>
            work.ExecuteInTransactionAsync<Result>(async token =>
            {
                var ledger = await repository.LockAsync(attempt, token);
                token.ThrowIfCancellationRequested();
                if (ledger?.Current is not { } scope || CurrentQuote(ledger, attempt) is not { } quote
                    || !Matches(attempt, quote, ledger.Budget))
                    return AccessErrors.Wrong;

                if (ledger.Entry is { } previous)
                {
                    if (previous.Quote != quote || previous.Receipt is not null
                        || previous.Reservation.ClaimedAttemptId.HasValue || !Covered(attempt, previous, ledger.Budget))
                        return RequestErrors.ConcurrencyConflict;
                    return OpenRouterReservedUsagePolicy.Revalidate(attempt, OpenRouterUsagePhase.Dispatch,
                        scope, previous.Reservation, clock.GetUtcNow().UtcDateTime);
                }

                var budget = ledger.Budget;
                if (OpenRouterUsagePolicy.Revalidate(attempt.Binding, scope).IsFailure
                    || !OpenRouterUsageBudgetPolicy.HasRoom(budget, quote.Maximum))
                    return AccessErrors.Wrong;

                var reservation = new OpenRouterUsageReservation(attempt.OperationId, attempt.Binding, null,
                    quote.ExpiresAtUtc, true, true);
                repository.Set(new(attempt, quote, reservation), OpenRouterUsageBudgetPolicy.Hold(budget, quote.Maximum));
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> ClaimAsync(OpenRouterUsageAttempt attempt, OpenRouterUsageConnection opened, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ClaimOpenRouterUsage", () =>
            work.ExecuteInTransactionAsync<Result>(async token =>
            {
                var ledger = await repository.LockAsync(attempt, token);
                token.ThrowIfCancellationRequested();
                if (ledger?.Entry is not { } entry || entry.Receipt is not null || CurrentQuote(ledger, attempt) != entry.Quote
                    || !Covered(attempt, entry, ledger.Budget)) return RequestErrors.ConcurrencyConflict;

                var connection = resolver.Resolve(attempt, ledger.Current,
                    entry.Reservation, opened, token);
                if (connection.IsFailure) return connection.Error;

                // Desde el commit, incluso un corte sin respuesta conserva el máximo y bloquea otro envío.
                var taken = entry.Reservation with { ClaimedAttemptId = attempt.AttemptId };
                repository.Set(entry with { Reservation = taken }, ledger.Budget);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> ReconcileAsync(OpenRouterUsageAttempt attempt, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReconcileOpenRouterUsage", () =>
            work.ExecuteInTransactionAsync<Result>(async token =>
            {
                var ledger = await repository.LockAsync(attempt, token);
                token.ThrowIfCancellationRequested();
                if (ledger?.Entry is not { } entry || entry.Attempt != attempt
                    || attempt.AttemptId == Guid.Empty
                    || entry.Reservation.ClaimedAttemptId is { } claimed && claimed != attempt.AttemptId
                    || !Matches(attempt, entry.Quote, ledger.Budget)) return AccessErrors.Wrong;

                if (entry.Reservation.ClaimedAttemptId is null)
                    return ReleaseExpired(attempt, entry, ledger.Budget);

                // La autorización contable es del registro original. No vuelve a habilitar la entrega.
                var reading = await repository.LockReceiptAsync(attempt, token);
                token.ThrowIfCancellationRequested();
                if (reading is not { Authorized: true, Final: true, Receipt: { } receipt }
                    || reading.Quote != entry.Quote || !ValidReceipt(entry, receipt))
                    return RequestErrors.ConcurrencyConflict;
                if (entry.Receipt is { } prior)
                    return prior == receipt ? Result.Success() : RequestErrors.ConcurrencyConflict;

                var budget = ledger.Budget;
                if (!Covered(attempt, entry, budget) || !OpenRouterUsageBudgetPolicy.CanPost(budget, receipt.Amount))
                    return RequestErrors.ConcurrencyConflict;
                repository.Set(entry with { Receipt = receipt },
                    OpenRouterUsageBudgetPolicy.Close(budget, entry.Quote.Maximum, receipt.Amount));
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> ReleaseRejectedAsync(OpenRouterUsageAttempt attempt, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReleaseRejectedOpenRouterUsage", () =>
            work.ExecuteInTransactionAsync<Result>(async token =>
            {
                var ledger = await repository.LockAsync(attempt, token);
                token.ThrowIfCancellationRequested();
                if (ledger?.Entry is not { Receipt: null } entry || entry.Attempt != attempt || attempt.AttemptId == Guid.Empty
                    || entry.Reservation.ClaimedAttemptId != attempt.AttemptId) return RequestErrors.ConcurrencyConflict;
                return Release(attempt, entry, ledger.Budget);
            }, CommitPolicy.OnSuccess, ct));

    private OpenRouterUsageQuote? CurrentQuote(OpenRouterUsageLedger ledger, OpenRouterUsageAttempt attempt)
    {
        if (ledger.Tariff is not { Authorized: true, Quote: { } quote } tariff
            || attempt.AttemptId == Guid.Empty || tariff.AttemptId != attempt.AttemptId
            || tariff.FromUtc.Kind != DateTimeKind.Utc || tariff.UntilUtc.Kind != DateTimeKind.Utc)
            return null;

        // El transporte HTTP y la oferta deben coincidir antes de reservar, al tomar, al enviar y al entregar.
        // La conciliación usa el comprobante original y no depende de una ruta que pudo retirarse.
        if (attempt.Binding.Request.Classification is not null
            && (tariff.ClassificationRoute != classificationRoute
                || classificationRoute is not null && classificationRoute.Model != attempt.Binding.Request.Model))
            return null;

        var now = clock.GetUtcNow().UtcDateTime;
        if (attempt.Binding.Request.Classification is { } grant
            && (!ledger.Budget.Limit.Equals(grant.MonthlyClassificationBudget)
                || ledger.Budget.Daily is not { } day || !day.Limit.Equals(grant.DailyClassificationBudget)
                || ledger.Entry?.Reservation.ClaimedAttemptId is null && day.DayUtc != DateOnly.FromDateTime(now)))
            return null;
        return tariff.FromUtc <= now && now < tariff.UntilUtc && now < quote.ExpiresAtUtc ? quote : null;
    }

    private Result ReleaseExpired(OpenRouterUsageAttempt attempt, OpenRouterUsageEntry entry, OpenRouterUsageBudget budget)
    {
        if (entry.Receipt is not null || entry.Quote.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime)
            return RequestErrors.ConcurrencyConflict;
        return Release(attempt, entry, budget);
    }

    private Result Release(OpenRouterUsageAttempt attempt, OpenRouterUsageEntry entry, OpenRouterUsageBudget budget)
    {
        if (entry.Released) return Result.Success();
        if (!Covered(attempt, entry, budget)) return RequestErrors.ConcurrencyConflict;

        repository.Set(entry with { Released = true }, OpenRouterUsageBudgetPolicy.Close(budget, entry.Quote.Maximum, null));
        return Result.Success();
    }

    private static bool Matches(OpenRouterUsageAttempt attempt, OpenRouterUsageQuote quote, OpenRouterUsageBudget budget) =>
        attempt.OperationId != Guid.Empty && quote.OperationId == attempt.OperationId && quote.Binding == attempt.Binding
        && OpenRouterUsageBudgetPolicy.Matches(attempt, quote, budget)
        && quote.TurnId != Guid.Empty && quote.TariffId != Guid.Empty && quote.ExpiresAtUtc.Kind == DateTimeKind.Utc
        && quote.WindowId != Guid.Empty && quote.WindowId == budget.WindowId && budget.Account == attempt.Binding.Account
        && quote.Maximum.Amount > 0 && TechnicalAmount(quote.Maximum)
        && budget.Spent.Amount >= 0 && budget.Held.Amount >= 0 && budget.Limit.Amount >= 0
        && budget.Limit.Currency.Equals(quote.Maximum.Currency) && budget.Spent.Currency.Equals(quote.Maximum.Currency)
        && budget.Held.Currency.Equals(quote.Maximum.Currency);

    private static bool ValidReceipt(OpenRouterUsageEntry entry, OpenRouterUsageReceipt receipt) =>
        receipt.Attempt == entry.Attempt && !string.IsNullOrWhiteSpace(receipt.Reference)
        && TechnicalAmount(receipt.Amount) && receipt.Amount.Currency.Equals(entry.Quote.Maximum.Currency);

    // ADR 0051. Un importe técnico que no entra en numeric(24,12) no es evidencia exacta.
    private static bool TechnicalAmount(Money amount) =>
        amount.Amount is >= 0 and < 1_000_000_000_000m && amount.Round(12).Amount == amount.Amount;

    private static bool Covered(OpenRouterUsageAttempt attempt, OpenRouterUsageEntry entry, OpenRouterUsageBudget budget) =>
        MatchesEntry(attempt, entry, budget) && OpenRouterUsageBudgetPolicy.Covers(budget, entry.Quote.Maximum);

    private static bool MatchesEntry(OpenRouterUsageAttempt attempt, OpenRouterUsageEntry entry, OpenRouterUsageBudget budget) =>
        !entry.Released && entry.Attempt == attempt && Matches(attempt, entry.Quote, budget)
        && entry.Reservation.OperationId == attempt.OperationId && entry.Reservation.Binding == attempt.Binding
        && entry.Reservation.ExpiresAtUtc == entry.Quote.ExpiresAtUtc;
}
