using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Una sola lectura para anunciar y para autorizar. Exige las dos conexiones comprobadas, ambos topes y lugar para
/// el máximo de un pedido en el día y el mes. Si algo falta, el pedido sale sin clasificar.
/// </summary>
internal sealed class HelpdeskClassificationTermsResolver(IOpenRouterConnectionRepository connections,
    IJiraConnectionRepository jira, IHelpdeskClassificationSettingsRepository settings,
    IPlatformClassificationBalanceReader balances, OpenRouterClassificationTariff tariff, TimeProvider clock)
{
    internal async Task<HelpdeskClassificationTerms?> ResolveAsync(uint? settingsVersion, CancellationToken ct)
    {
        if (settingsVersion is not > 0) return null;
        if (await settings.ReadAsync(settingsVersion.Value, ct) is not
            { Daily: { Amount: > 0 } daily, Monthly: { Amount: > 0 } monthly } budgets
            || !daily.Currency.Equals(budgets.Currency) || !monthly.Currency.Equals(budgets.Currency)) return null;
        var (version, connection) = await connections.ReadAsync(ct);
        if (version == 0 || connection is not { LastTestSucceeded: true }
            || await jira.FindAsync(ct) is not { LastTestSucceeded: true }) return null;
        var maximum = tariff.Maximum(budgets.Currency);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (await balances.ReadAsync(today, budgets.Currency, ct) is not { } used
            || daily.Amount - used.Daily.Amount < maximum.Amount
            || monthly.Amount - used.Monthly.Amount < maximum.Amount) return null;
        return new(connection.ChangedBy, version, settingsVersion.Value, daily, monthly, maximum);
    }
}
