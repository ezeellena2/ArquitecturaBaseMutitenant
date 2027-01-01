using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>Contrasta cada aviso con la relectura de la misma organización y su destinatario antes de entregarlo.</summary>
internal sealed class ModuleNoticePolicy(TenantStatus tenant, MemberStatus member,
    IReadOnlyCollection<string> organizationPermissions, DateTime nowUtc)
{
    private bool CanReceive => tenant == TenantStatus.Active && member == MemberStatus.Active
        && organizationPermissions.Contains(Permissions.Modules.Manage, StringComparer.Ordinal);

    // El programador aporta el inicio del preaviso en la zona del último día, sin restar horas al vencimiento UTC.
    internal bool AccessEnding(FeatureDefinition module, IReadOnlyList<TenantFeatureRow> grants,
        DateOnly lastDay, DateTime noticeDueAtUtc) =>
        CanReceive && nowUtc >= noticeDueAtUtc
        && OrganizationModuleStatePolicy.Effective(module, grants, nowUtc) == (true, lastDay);

    internal ModuleEndReason? AccessEnded(FeatureDefinition module, IReadOnlyList<TenantFeatureRow> grants,
        DateTime expectedEndUtc)
    {
        if (!CanReceive || nowUtc < expectedEndUtc ||
            TenantFeatureRow.IsModuleEnabled(grants, module.Key, module.DefaultEnabled, nowUtc)) return null;

        var last = LastCut(module, grants);
        if ((last?.EndedAtUtc ?? last?.ExpiresAtUtc) != expectedEndUtc) return null;
        return last?.EndedAtUtc is null ? ModuleEndReason.Date : ModuleEndReason.Platform;
    }

    // Solo se relee como pendiente la prueba comercial sin cancelar. Una cortesía no es una prueba comercial.
    internal bool TrialEnded(FeatureDefinition module, IReadOnlyList<TenantFeatureRow> grants,
        (Guid TrialId, DateTime EndsAtUtc) scheduled, (Guid TrialId, DateTime EndsAtUtc)? pending, bool hasSubscription)
    {
        if (!CanReceive || scheduled.TrialId == Guid.Empty || pending != scheduled || nowUtc < scheduled.EndsAtUtc ||
            hasSubscription || TenantFeatureRow.IsModuleEnabled(grants, module.Key, module.DefaultEnabled, nowUtc)) return false;

        // Un mensaje tardío tampoco describe un corte posterior de otra vía que ya terminó.
        var last = LastCut(module, grants);
        return last is null || (last.EndedAtUtc ?? last.ExpiresAtUtc) <= scheduled.EndsAtUtc;
    }

    // La vigencia publicada identifica el precio. Un contrato posterior al corte puede tener aviso pendiente.
    internal bool PriceChanging((Guid PriceId, Guid SubscriptionId, Money Amount, DateTime StartsAtUtc) scheduled,
        (Guid PriceId, Guid SubscriptionId, Money Amount, DateTime StartsAtUtc)? pending, DateTime noticeDueAtUtc) =>
        CanReceive && nowUtc >= noticeDueAtUtc && scheduled.PriceId != Guid.Empty && scheduled.SubscriptionId != Guid.Empty
        && scheduled.Amount is not null && pending == scheduled;

    private TenantFeatureRow? LastCut(FeatureDefinition module, IReadOnlyList<TenantFeatureRow> grants) =>
        grants.Where(row => row.Key == module.Key && (row.EndedAtUtc ?? row.ExpiresAtUtc) <= nowUtc)
            .MaxBy(row => row.EndedAtUtc ?? row.ExpiresAtUtc);
}
