using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>El máximo de clasificación ocupa ambos períodos dentro de una única escritura del libro.</summary>
internal static class OpenRouterUsageBudgetPolicy
{
    internal static bool Matches(OpenRouterUsageAttempt attempt, OpenRouterUsageQuote quote, OpenRouterUsageBudget budget)
    {
        if (attempt.Binding.Request.Classification is not { } grant)
            return budget.Purpose is null && budget.Daily is null && quote.DayUtc is null;

        return budget.Purpose == PlatformClassificationAuthorization.Purpose
            && grant.RequestId == attempt.OperationId && grant.AuthorizationId == attempt.AttemptId
            && budget.Daily is { } day && day.DayUtc == quote.DayUtc && day.MonthUtc == budget.MonthUtc
            && day.Held.Amount >= 0 && day.Spent.Amount >= 0 && day.Limit.Amount >= 0
            && day.Held.Currency.Equals(quote.Maximum.Currency) && day.Spent.Currency.Equals(quote.Maximum.Currency)
            && day.Limit.Currency.Equals(quote.Maximum.Currency);
    }

    internal static bool HasRoom(OpenRouterUsageBudget budget, Money maximum) =>
        Fits(budget.Limit, budget.Spent, budget.Held, maximum)
        && (budget.Daily is not { } day || Fits(day.Limit, day.Spent, day.Held, maximum));

    private static bool Fits(Money limit, Money spent, Money held, Money maximum) =>
        limit.Amount - spent.Amount >= held.Amount && limit.Amount - spent.Amount - held.Amount >= maximum.Amount;

    internal static bool Covers(OpenRouterUsageBudget budget, Money maximum) =>
        budget.Held.Amount >= maximum.Amount && (budget.Daily is not { } day || day.Held.Amount >= maximum.Amount);

    internal static bool Posted(OpenRouterUsageBudget budget, Money charge) =>
        budget.Spent.Amount >= charge.Amount && (budget.Daily is not { } day || day.Spent.Amount >= charge.Amount);

    internal static bool CanPost(OpenRouterUsageBudget budget, Money charge) =>
        charge.Amount <= decimal.MaxValue - budget.Spent.Amount
        && (budget.Daily is not { } day || charge.Amount <= decimal.MaxValue - day.Spent.Amount);

    internal static OpenRouterUsageBudget Hold(OpenRouterUsageBudget budget, Money maximum) =>
        budget with
        {
            Held = budget.Held.Add(maximum),
            Daily = budget.Daily is { } day ? day with { Held = day.Held.Add(maximum) } : null,
        };

    internal static OpenRouterUsageBudget Close(OpenRouterUsageBudget budget, Money maximum, Money? charge) =>
        budget with
        {
            Held = budget.Held.Subtract(maximum),
            Spent = charge is null ? budget.Spent : budget.Spent.Add(charge),
            Daily = budget.Daily is { } day ? day with
            {
                Held = day.Held.Subtract(maximum),
                Spent = charge is null ? day.Spent : day.Spent.Add(charge),
            } : null,
        };
}
