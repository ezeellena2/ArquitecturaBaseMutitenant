using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Admisión financiera interna, dentro de la única UOW del turno. No concede autorización de ejecución. El cupo diario y el
/// tope mensual se miran acá también antes de leer una subida (<see cref="CheckAsync"/>, ADR 0064 §2), con el mismo día, el
/// mismo mes y las mismas reglas que admiten un turno, pero por el reader y sin abrir una transacción.
/// </summary>
internal sealed class AssistantLimitGuard(IAssistantFinanceRepository repository, ITimeZoneService zones, AssistantQuotaDayResolver days,
    TimeProvider clock, IAssistantFinanceReader reader)
{
    public async Task<Result<AssistantFinancialOperation>> ReserveAsync(AssistantFinanceAdmission input, CancellationToken ct)
    {
        Validate(input);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var day = DayOf(input, nowUtc);
        await repository.LockAsync(input.Binding, input.OperationId, ct);
        // A durable released operation remains a replay, and never admits another provider effect.
        if (await repository.GetOperationAsync(input.Binding, input.OperationId, ct) is { } previous) return previous;
        var own = input.Mode == AssistantMode.OwnKey;
        AssistantPlatformKeyDailyQuota? platformQuota = null;
        AssistantOwnKeyDailyQuota? ownQuota = null;
        if (input.Binding.UserId is { } userId)
        {
            (platformQuota, ownQuota) = await QuotasAsync(day, userId, own, ct);
            var others = await repository.ListOtherQuotaDaysAsync(userId, day.OrganizationId, Funding(own), day.Day, nowUtc, ct);
            var tally = days.Tally(day, [.. others, RowOf(platformQuota, ownQuota)], input.DailyLimit, nowUtc);
            if (!AssistantDailyQuotaRule.CanReserve(tally.ReservedQueries, tally.ConsumedQueries, input.DailyLimit))
                return DailyReached(input.DailyLimit, nowUtc, tally);
        }
        var reserved = (input.Binding.IsChannel && !input.OffersAuthoring || input.SingleCall)
            ? AssistantCostPolicy.ReserveCall(input.Price, false, input.OffersAuthoring)
            : AssistantCostPolicy.ReserveTurn(input.Price, input.EligibleTitlePrice, input.OffersAuthoring);
        // ResolveAsync carries the platform budget for Business and Consumer actors. Binding selects scope.
        var budget = HasMonthlyBudget(input.Binding.Access) ? input.ConfigurationBudget : null;
        AssistantBudgetMonth? month = null;
        IReadOnlyList<AssistantBudgetMonth> newMonths = [];
        if (HasMonthlyBudget(input.Binding.Access))
        {
            if (!AssistantContractPolicy.IsValidBudget(budget)) return AssistantErrors.SettingsNotConfigured;
            (month, newMonths) = await CurrentMonthAsync(input, nowUtc, ct);
            var used = await repository.GetCommittedAndReservedAmountAsync(month.Id, Funding(own), ct);
            if (AssistantCostPolicy.MonthlyRefusal(input.Binding.Access, used, reserved, budget!, nowUtc, month.EndUtc) is { } refused) return refused;
        }
        foreach (var newMonth in newMonths) repository.Add(newMonth);
        if (ownQuota is not null)
        {
            ownQuota.Reserve();
            ownQuota.KeepUntil(day.ResetAtUtc);
            repository.Add(ownQuota);
        }
        if (platformQuota is not null)
        {
            platformQuota.Reserve();
            platformQuota.KeepUntil(day.ResetAtUtc);
            repository.Add(platformQuota);
        }
        var operation = AssistantFinancialOperation.Create(input.OperationId, input.Binding,
            Funding(own), day.Day, input.DailyLimit,
            month?.Id, budget, reserved, AssistantPriceSnapshotBuilder.Copy(input.Price),
            input.EligibleTitlePrice is null ? null : AssistantPriceSnapshotBuilder.Copy(input.EligibleTitlePrice), nowUtc);
        repository.Add(operation);
        return operation;
    }

    /// <summary>
    /// Lo que respondería la admisión de un turno con el cupo diario y el tope mensual, sin reservar, sin bloquear, sin escribir
    /// y sin transacción: la subida que no tendría turno no se lee ni se guarda (ADR 0064 §2). Sin un tope mensual válido no
    /// decide; el turno responde lo suyo.
    /// </summary>
    public async Task<Result> CheckAsync(AssistantFinanceAdmission input, CancellationToken ct)
    {
        Validate(input);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var day = DayOf(input, nowUtc);
        if (input.Binding.UserId is { } userId)
        {
            var tally = days.Tally(day, await reader.ListDailyQuotaAsync(userId, day.OrganizationId, input.Mode, day.Day, nowUtc, ct),
                input.DailyLimit, nowUtc);
            if (!AssistantDailyQuotaRule.CanReserve(tally.ReservedQueries, tally.ConsumedQueries, input.DailyLimit))
                return DailyReached(input.DailyLimit, nowUtc, tally);
        }
        var budget = HasMonthlyBudget(input.Binding.Access) ? input.ConfigurationBudget : null;
        if (!AssistantContractPolicy.IsValidBudget(budget)) return Result.Success();
        var reserved = (input.Binding.IsChannel && !input.OffersAuthoring || input.SingleCall)
            ? AssistantCostPolicy.ReserveCall(input.Price, false, input.OffersAuthoring)
            : AssistantCostPolicy.ReserveTurn(input.Price, input.EligibleTitlePrice, input.OffersAuthoring);
        return await CheckMonthAsync(input.Binding.Access, input.Mode, reserved, budget!, nowUtc, input.OrganizationTimeZoneId, ct);
    }

    internal Task<Result> CheckChannelMonthAsync(AssistantChannelModel model, string timeZoneId, bool preview, CancellationToken ct) =>
        CheckMonthAsync(Access.Business, model.Binding.Mode,
            preview ? AssistantCostPolicy.ReserveTurn(model.Price, null) : AssistantCostPolicy.ReserveCall(model.Price, false),
            model.Budget, clock.GetUtcNow().UtcDateTime, timeZoneId, ct);

    private async Task<Result> CheckMonthAsync(Access access, AssistantMode mode, Money reserved, Money budget,
        DateTime nowUtc, string organizationTimeZoneId, CancellationToken ct)
    {
        var personal = access == Access.Consumer;
        // El período en curso ya abierto; si no lo hay, el que abriría el turno, que todavía no tiene nada reservado ni gastado.
        var latest = personal ? await reader.FindLatestPersonalMonthAsync(nowUtc, ct) : await reader.FindLatestMonthAsync(nowUtc, ct);
        if (latest is not null && nowUtc < latest.EndUtc)
        {
            var used = personal
                ? await reader.FindPersonalCommittedAndReservedAmountAsync(latest.Id, ct)
                : await reader.FindCommittedAndReservedAmountAsync(latest.Id, Funding(mode == AssistantMode.OwnKey), ct);
            return AssistantCostPolicy.MonthlyRefusal(access, used, reserved, budget, nowUtc, latest.EndUtc) is { } refused ? refused : Result.Success();
        }
        var zone = personal ? TimeZoneInfo.Utc.Id : organizationTimeZoneId;
        var opened = PeriodsToOpen(zone, latest?.Month, latest?.EndUtc, nowUtc)[^1];
        return AssistantCostPolicy.MonthlyRefusal(access, 0m, reserved, budget, nowUtc, opened.EndUtc) is { } first ? first : Result.Success();
    }

    private static void Validate(AssistantFinanceAdmission input)
    {
        input.Binding.Validate();
        if ((input.Binding.IsChannel ? input.DailyLimit != 0 : input.DailyLimit < 1) || !Enum.IsDefined(input.Mode) || input.Mode == AssistantMode.OwnKey && input.Binding.Access != Access.Business)
            throw new ArgumentException("Admission requires a valid server configuration.", nameof(input));
    }

    /// <summary>
    /// El día de los contadores diarios de IA, el mismo para un turno y para una subida (271): el de la zona de la organización
    /// en ella, con su cupo, y el de la zona del perfil fuera de una, que la preparación deja en la admisión.
    /// </summary>
    private AssistantQuotaDay DayOf(AssistantFinanceAdmission input, DateTime nowUtc) => days.Of(
        AssistantQuotaDayResolver.OrganizationOf(input.Binding.Access, input.Binding.ScopeTenantId), nowUtc, input.OrganizationTimeZoneId);

    private async Task<(AssistantPlatformKeyDailyQuota? Platform, AssistantOwnKeyDailyQuota? Own)> QuotasAsync(AssistantQuotaDay day,
        Guid userId, bool own, CancellationToken ct) => own
        ? (null, await repository.GetOwnQuotaAsync(userId, day.Day, ct) ?? AssistantOwnKeyDailyQuota.Create(userId, day.Day))
        : (await repository.GetPlatformQuotaAsync(userId, day.OrganizationId, day.Day, ct)
            ?? AssistantPlatformKeyDailyQuota.Create(userId, day.OrganizationId, day.Day), null);

    private static AssistantDailyQuotaUsageRow RowOf(AssistantPlatformKeyDailyQuota? platform, AssistantOwnKeyDailyQuota? own) => own is null
        ? new(platform!.DayUtc, platform.ConsumedQueries, platform.ReservedQueries, platform.ExpiresAtUtc)
        : new(own.DayUtc, own.ConsumedQueries, own.ReservedQueries, own.ExpiresAtUtc);

    private static Error DailyReached(int limit, DateTime nowUtc, AssistantQuotaTally tally) =>
        AssistantErrors.LimitDailyReached(AssistantCostPolicy.RetrySeconds(nowUtc, tally.ResetAtUtc), limit, tally.ResetAtUtc);

    private static bool HasMonthlyBudget(Access access) => access is Access.Business or Access.Consumer;

    /// <summary>El período en curso de la organización o global de Personas y los que hay que abrir para llegar a él; solo la admisión los guarda.</summary>
    private async Task<(AssistantBudgetMonth Month, IReadOnlyList<AssistantBudgetMonth> Created)> CurrentMonthAsync(
        AssistantFinanceAdmission input, DateTime nowUtc, CancellationToken ct)
    {
        if (input.Binding.Access == Access.Consumer)
        {
            var personalMonth = await repository.GetLatestPersonalMonthAsync(nowUtc, ct);
            if (personalMonth is not null && nowUtc < personalMonth.EndUtc) return (personalMonth, []);
            AssistantBudgetMonth[] personalCreated = [.. PeriodsToOpen(TimeZoneInfo.Utc.Id, personalMonth?.Month, personalMonth?.EndUtc, nowUtc)
                .Select(period => AssistantBudgetMonth.CreatePersonal(period.Month, period.StartUtc, period.EndUtc))];
            return (personalCreated[^1], personalCreated);
        }
        var organizationId = input.Binding.ScopeTenantId!.Value;
        var month = await repository.GetLatestMonthAsync(organizationId, nowUtc, ct);
        if (month is not null && nowUtc < month.EndUtc) return (month, []);
        AssistantBudgetMonth[] created = [.. PeriodsToOpen(input.OrganizationTimeZoneId, month?.Month, month?.EndUtc, nowUtc)
            .Select(period => AssistantBudgetMonth.Create(organizationId, period.Month, input.OrganizationTimeZoneId, period.StartUtc, period.EndUtc))];
        return (created[^1], created);
    }

    /// <summary>
    /// Los períodos que hay que abrir para llegar al de ahora, en orden, desde el último abierto (o desde ninguno: el mes civil de
    /// ahora en la zona); el último es el actual. Authorized transition: frozen periods stay intact; every next period starts at
    /// the previous end. Empty elapsed months are materialized too, so a zone change never reopens a civil month or leaves a gap.
    /// </summary>
    private List<(DateOnly Month, DateTime StartUtc, DateTime EndUtc)> PeriodsToOpen(string zone, DateOnly? lastMonth,
        DateTime? lastEndUtc, DateTime nowUtc)
    {
        var periods = new List<(DateOnly Month, DateTime StartUtc, DateTime EndUtc)>();
        DateOnly month;
        DateTime endUtc;
        if (lastMonth is { } previous && lastEndUtc is { } previousEnd) (month, endUtc) = (previous, previousEnd);
        else
        {
            var local = zones.ConvertToLocal(nowUtc, zone);
            month = new DateOnly(local.Year, local.Month, 1);
            endUtc = EndOf(month, zone);
            periods.Add((month, zones.GetDayRangeUtc(month, zone).StartUtc, endUtc));
        }
        while (nowUtc >= endUtc)
        {
            var startUtc = endUtc;
            month = month.AddMonths(1);
            endUtc = EndOf(month, zone);
            periods.Add((month, startUtc, endUtc));
        }
        return periods;
    }

    private DateTime EndOf(DateOnly month, string zone) => zones.GetDayRangeUtc(month.AddMonths(1), zone).StartUtc;

    private static AssistantKeyFunding Funding(bool own) => own ? AssistantKeyFunding.OwnKey : AssistantKeyFunding.PlatformKey;

    public static AssistantDailyQuotaRow Describe(int consumed, int reserved, int limit, DateTime resetAtUtc)
    {
        var remaining = (int)Math.Max(0L, (long)limit - consumed - reserved);
        return new(consumed, reserved, limit, remaining > AssistantTechnicalLimits.RemainingMessagesNotice ? null : remaining, resetAtUtc);
    }
}
