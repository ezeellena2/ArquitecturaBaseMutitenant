using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Arma lo que ve una persona al abrir el Asistente: si aceptó el aviso, qué puede consultar, cuánto le queda hoy y cuándo se repone.
/// </summary>
internal sealed class AssistantStateBuilder(AssistantNoticePolicy notices, ICurrentUser user,
    AssistantStateConfigurationBuilder configuration, AssistantToolResolver tools, IAssistantFinanceReader finance, AssistantQuotaDayResolver days, AssistantSpeechModelPolicy audio, AssistantScreenContextPolicy screenContext, TimeProvider clock)
{
    internal async Task<Result<AssistantStateResponse>> BuildAsync(CancellationToken ct)
    {
        var version = notices.CurrentVersion;
        var authorized = await notices.CheckVersionAsync(version, ct);
        if (authorized.IsFailure) return authorized.Error;
        var owner = user.UserId!.Value;
        var accepted = await notices.IsAcceptedAsync(owner, version, ct);
        var current = await configuration.BuildAsync(ct);
        var quick = new List<AssistantQuickQueryResponse>();
        if (accepted)
            foreach (var query in AssistantQuickCatalog.All.Where(query => query.Access == user.Access))
                if (await tools.IsAvailableAsync(query.ToolKey, ct)) quick.Add(new(query.Key, query.LabelKey));
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // 271: el mismo día que admite un turno; sin una sesión que se pueda leer, el de UTC.
        var day = await days.CurrentAsync(nowUtc, ct) ?? days.Of(null, nowUtc, TimeZoneInfo.Utc.Id);
        var usage = days.Tally(day, await finance.ListDailyQuotaAsync(owner, day.OrganizationId, current.Mode, day.Day, nowUtc, ct),
            current.DailyLimit, nowUtc);
        var quota = AssistantLimitGuard.Describe(usage.ConsumedQueries, usage.ReservedQueries, current.DailyLimit, usage.ResetAtUtc);
        var (budget, cost, monthResetAtUtc) = user.Access == Access.Business
            ? await ReadMonthAsync(current, nowUtc, ct) : (null, null, null);
        var progress = budget is { Amount: > 0 } && cost is not null
            ? DescribeBudget(cost, budget) : null;
        var (monthlyLimitReached, monthlyResetAtUtc) = user.Access == Access.Consumer
            ? await ReadPersonalMonthlyStateAsync(current, nowUtc, ct)
            : progress?.Status == AssistantBudgetStatus.LimitReached
                ? (true, monthResetAtUtc)
                : (false, (DateTime?)null);
        var recording = user.Access == Access.Business && accepted ? await audio.DescribeRecordingAsync(ct) : null;
        // Recheck live authorization and consent after every projection; GET never records acceptance.
        authorized = await notices.CheckVersionAsync(version, ct);
        if (authorized.IsFailure) return authorized.Error;
        accepted = await notices.IsAcceptedAsync(owner, version, ct);
        authorized = await notices.CheckVersionAsync(version, ct);
        if (authorized.IsFailure) return authorized.Error;
        return new AssistantStateResponse(current.Configured, current.CanConfigure, current.Models,
            accepted ? quick : [], quota.Limit, quota.ResetAtUtc, quota.Remaining, budget, cost,
            version, accepted, current.RetentionDays, AssistantTechnicalLimits.MaxAttachmentBytes, AssistantTechnicalLimits.MaxAttachments, progress, day.TimeZoneId)
        {
            AudioRecording = accepted ? recording : null,
            MonthlyLimitReached = monthlyLimitReached,
            MonthlyResetAtUtc = monthlyResetAtUtc,
            Context = screenContext.IsWritesEnabled,
        };
    }

    private async Task<(bool LimitReached, DateTime? ResetAtUtc)> ReadPersonalMonthlyStateAsync(AssistantStateConfigurationRow current, DateTime nowUtc, CancellationToken ct)
    {
        if (!current.Configured || current.MonthlyBudget is not { } personalBudget) return (false, null);
        if (personalBudget.Amount <= 0m) return (true, new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1));
        var month = await finance.FindLatestPersonalMonthAsync(nowUtc, ct);
        if (month is null || nowUtc >= month.EndUtc) return (false, null);
        var used = await finance.FindPersonalUsedCostAsync(month.Id, ct);
        return used is not null && used.Amount >= personalBudget.Amount ? (true, month.EndUtc) : (false, null);
    }

    private async Task<(Money? Budget, Money? Cost, DateTime? ResetAtUtc)> ReadMonthAsync(AssistantStateConfigurationRow current, DateTime nowUtc, CancellationToken ct)
    {
        var month = await finance.FindLatestMonthAsync(nowUtc, ct);
        if (month is not null && nowUtc < month.EndUtc)
        {
            var funding = current.Mode == AssistantMode.OwnKey ? AssistantKeyFunding.OwnKey : AssistantKeyFunding.PlatformKey;
            var recorded = await finance.FindMonthCostAsync(month.Id, funding, ct);
            if (recorded.MonthlyBudget is not null) return (recorded.MonthlyBudget, recorded.UsedCost, month.EndUtc);
        }
        // Admission owns the consecutive zone transition. With no opened current period there is no recorded cost;
        // GET must neither reopen the expired snapshot nor materialize empty intermediate periods.
        if (!current.Configured || current.MonthlyBudget is null) return (null, null, null);
        return (current.MonthlyBudget, new Money(0m, current.MonthlyBudget.Currency), month is not null && nowUtc < month.EndUtc ? month.EndUtc : null);
    }

    internal static AssistantBudgetProgressResponse DescribeBudget(Money cost, Money budget)
    {
        if (cost.Currency != budget.Currency) throw new InvalidOperationException("State requires one budget currency.");
        var fraction = cost.Amount / budget.Amount;
        return new(fraction, fraction >= 1m ? AssistantBudgetStatus.LimitReached
            : fraction >= AssistantTechnicalLimits.BudgetNearFraction ? AssistantBudgetStatus.NearLimit : AssistantBudgetStatus.WithinLimit);
    }
}
