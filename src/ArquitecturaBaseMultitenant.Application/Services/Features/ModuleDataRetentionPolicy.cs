using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Resuelve la guarda bajo el bloqueo del ciclo. Un corte del servicio no cambia las vías de uso.</summary>
internal sealed class ModuleDataRetentionPolicy(TimeProvider clock, ITenantContext tenant)
{
    internal ModuleDataRetention? Begin(ModuleDataCycle cycle, FeatureDefinition module,
        IReadOnlyList<TenantFeatureRow> grants, ModuleRetentionPeriods periods)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (!InScope(cycle) || module.Key != cycle.Key || !module.Supports(TenantKind.Business) || !periods.IsValid
            || TenantFeatureRow.IsModuleEnabled(grants, cycle.Key, module.DefaultEnabled, now)) return null;
        var lostAt = LastLoss(cycle, grants, now);
        return lostAt is null ? null : new(cycle, lostAt.Value, periods);
    }

    internal ModuleDataStep Next(ModuleDataRetention state, ModuleDataCycle requested, IReadOnlyList<TenantFeatureRow> grants)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (state.Cancelled || !InScope(requested) || state.Cycle != requested || !state.Periods.IsValid)
            return ModuleDataStep.Ignore;
        if (TenantFeatureRow.IsModuleEnabled(grants, requested.Key, false, now))
            return state.FirstBatchCommitted ? ModuleDataStep.AlertPlatform : ModuleDataStep.Cancel;
        if (LastLoss(requested, grants, now) != state.LostAtUtc) return ModuleDataStep.Ignore;
        if (state.NoticeImpossible) return ModuleDataStep.AlertPlatform;
        if (state.NoticeAcceptedAtUtc is not { } accepted)
            return now < state.NoticeDueAtUtc ? ModuleDataStep.Wait : ModuleDataStep.Notify;
        if (accepted.Kind != DateTimeKind.Utc || accepted < state.LostAtUtc || accepted > now)
            return ModuleDataStep.AlertPlatform;
        if (now < state.PurgeAtUtc) return ModuleDataStep.Wait;
        return state.FirstBatchCommitted ? ModuleDataStep.ContinueBatch : ModuleDataStep.StartBatch;
    }

    private bool InScope(ModuleDataCycle cycle) => cycle.IsValid && tenant.TenantKind == TenantKind.Business
        && tenant.TenantId == cycle.TenantId;

    private static DateTime? LastLoss(ModuleDataCycle cycle, IReadOnlyList<TenantFeatureRow> grants, DateTime nowUtc)
    {
        var last = grants.Where(row => row.Key == cycle.Key)
            .Max(row => row.EndedAtUtc ?? (row.ExpiresAtUtc <= nowUtc ? row.ExpiresAtUtc : null));
        return last is { Kind: DateTimeKind.Utc } && last <= nowUtc ? last : null;
    }
}
