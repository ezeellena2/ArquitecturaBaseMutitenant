using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Arma la página de uso del mes, con el gasto contra el presupuesto y lo que cada persona usó hoy.</summary>
internal sealed class AssistantUsageBuilder(IAssistantUsageReader reader, IAssistantSettingsReader settings,
    IUserDisplayNameReader names, DisplayFormatter formatter, AssistantQuotaDayResolver days, TimeProvider clock,
    ModuleLimitResolver limits, ITenantContext tenant)
{
    internal async Task<AssistantUsagePageResponse> BuildAsync(string month, AssistantUsageReadPage page, bool business, CancellationToken cancellationToken)
    {
        var personIds = page.Rows.Items.Where(value => value.CanShowPersonName && value.PersonId != null)
            .Select(value => value.PersonId!.Value).Distinct().ToArray();
        var displayNames = personIds.Length == 0 ? new Dictionary<Guid, string>()
            : await names.FindAsync(personIds, cancellationToken);
        var daily = business && page.IsCurrentMonth ? await ReadDailyAsync(page, cancellationToken) : null;
        var format = page.Rows.Items.Any(value => value.Day != null)
            ? await formatter.CreateForCurrentCultureAsync(TimeZoneInfo.Utc.Id, cancellationToken) : null;
        var items = page.Rows.Items.Select(value =>
        {
            var person = value is { Kind: AssistantUsageRowKind.Person, CanShowPersonName: true, PersonId: { } id } ? displayNames.GetValueOrDefault(id) : null;
            var displayName = value.Kind switch
            {
                AssistantUsageRowKind.Organization => value.OrganizationName ?? AssistantTexts.Get("Assistant.Usage.OrganizationUnavailable"),
                AssistantUsageRowKind.Person => person ?? AssistantTexts.Get("Assistant.Usage.PersonUnavailable"),
                AssistantUsageRowKind.Day => formatter.FormatDate(value.Day!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), format!),
                AssistantUsageRowKind.Personal => AssistantTexts.Get("Assistant.Usage.Personal"),
                _ => AssistantTexts.Get("Assistant.Usage.Operators")
            };
            var quota = value.PersonId is { } personId ? daily?.Invoke(personId) : null;
            return new AssistantUsageRowResponse(value.Kind, value.OrganizationId, value.PersonId, value.Day,
                displayName, value.Queries, value.InputTokens, value.OutputTokens, value.CacheWriteTokens,
                value.CacheReadTokens, value.Cost, quota?.Limit ?? value.DailyLimit, value.MonthlyBudget, quota,
                value.PeopleCount, value.FundingMode, business ? null : Progress(value.Cost, value.MonthlyBudget))
            { NamesPerson = person is not null };
        }).ToArray();
        return new(month, page.Cost, page.PlatformKeyCost, page.Budget, page.TotalQueries, page.PeopleCount,
            page.Rows.WithItems<AssistantUsageRowResponse>(items),
            Progress(page.Cost, page.Budget), page.OrganizationCount);
    }

    /// <summary>Lo usado hoy por cada persona de la página, contra el cupo del día de la organización; null si no trae personas.</summary>
    private async Task<Func<Guid, AssistantDailyUsageResponse>?> ReadDailyAsync(AssistantUsageReadPage page, CancellationToken cancellationToken)
    {
        var people = page.Rows.Items.Where(value => value.Kind == AssistantUsageRowKind.Person && value.PersonId != null)
            .Select(value => value.PersonId!.Value).Distinct().ToArray();
        if (people.Length == 0) return null;
        var configuration = await settings.FindOrganizationAsync(cancellationToken);
        var mode = configuration?.Mode ?? AssistantMode.PlatformKey;
        // 0069 §4: con la clave de la plataforma, el cupo del día de la organización del claim sale del resolvedor.
        var limit = mode == AssistantMode.OwnKey ? configuration!.DailyMessageLimit
            : (await limits.ResolveAsync(AssistantModuleLimitContributor.DailyMessagesKey, tenant.TenantId, cancellationToken)).Effective(null);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // 271: el día de los cupos de la organización es el de su zona, para todos sus miembros.
        var day = days.Of(null, nowUtc, await days.ZoneAsync(Domain.Users.Access.Business, TimeZoneInfo.Utc.Id, cancellationToken));
        var used = (await reader.ListDailyAsync(people, mode, day.Day, nowUtc, cancellationToken)).ToLookup(row => row.UserId, row => row.Usage);
        return person =>
        {
            var tally = days.Tally(day, [.. used[person]], limit, nowUtc);
            return new(day.Day, tally.ResetAtUtc, mode, tally.ConsumedQueries, limit,
                (long)tally.ConsumedQueries + tally.ReservedQueries >= limit);
        };
    }

    private static AssistantBudgetProgressResponse? Progress(Money cost, Money? budget) =>
        budget is { Amount: > 0 } ? AssistantStateBuilder.DescribeBudget(cost, budget) : null;
}
