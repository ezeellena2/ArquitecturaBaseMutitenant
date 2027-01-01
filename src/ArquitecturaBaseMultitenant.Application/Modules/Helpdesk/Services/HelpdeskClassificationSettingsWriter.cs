using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Revalida al operador y calcula el cambio de ambos topes en la moneda vigente de Plataforma.</summary>
internal sealed class HelpdeskClassificationSettingsWriter(OpenRouterConnectionGuard guard,
    IHelpdeskClassificationSettingsRepository repository, ICurrencyCatalog currencies)
{
    internal sealed record Change(HelpdeskClassificationSettingsRow? Before, HelpdeskClassificationSettingsRow? After);

    internal Task<Result<OpenRouterConnectionGuard.Actor>> AuthorizeAsync(CancellationToken ct,
        OpenRouterConnectionGuard.Actor? expected = null) => guard.AuthorizeAsync(false, ct, expected);

    internal async Task<Result<Change>> PrepareAsync(OpenRouterConnectionGuard.Actor actor, uint version,
        UpdateHelpdeskSettingsRequest? request, CancellationToken ct)
    {
        var access = await AuthorizeAsync(ct, actor);
        if (access.IsFailure) return access.Error;

        var before = await repository.ReadAsync(version, ct);
        var after = before;
        if (request is not null && (request.DailyClassificationBudget is not null || request.MonthlyClassificationBudget is not null))
        {
            if (before is null) return RequestErrors.InvalidRequest;
            var entry = await currencies.FindAsync(before.Currency.Value, ct);
            if (entry is not { IsEnabled: true, MinorUnits: int digits } || digits is < 0 or > 28
                || entry.Code != before.Currency.Value) return CurrencyCodeErrors.Invalid;

            var daily = request.DailyClassificationBudget?.Round(digits) ?? before.Daily;
            var monthly = request.MonthlyClassificationBudget?.Round(digits) ?? before.Monthly;
            if (!Valid(daily, before.Currency) || !Valid(monthly, before.Currency)) return RequestErrors.InvalidRequest;
            after = before with { Daily = daily, Monthly = monthly };
        }

        var current = await AuthorizeAsync(ct, actor);
        return current.IsSuccess ? new Change(before, after) : current.Error;
    }

    internal void Apply(HelpdeskSettings row, Change change, SecurityEventChanges changes)
    {
        if (change.After is not { } after || change.Before == after) return;
        repository.Set(row, after);
        changes.AddMoney("helpdeskDailyClassificationBudget", change.Before?.Daily, after.Daily);
        changes.AddMoney("helpdeskMonthlyClassificationBudget", change.Before?.Monthly, after.Monthly);
    }

    private static bool Valid(Money? amount, CurrencyCode currency) =>
        amount is null || amount.Currency == currency && amount.Amount is >= 0 and < 1_000_000_000_000m;
}
