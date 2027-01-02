using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>
/// Empieza la única prueba gratis del módulo. Con la organización, el módulo y la oferta bloqueados vuelve a leer las reglas y solo sigue
/// si la promesa es la misma que se revisó.
/// </summary>
internal sealed class OrganizationModuleTrialWriter(IOrganizationModuleRequestRepository offers, ITenantFeatureRepository features,
    IModuleTrialRepository trials, IOrganizationModuleStateReader states, OrganizationModuleResolver resolver,
    ModuleCalendarPolicy calendar, TenantFeatureWriter writer, IAuditLog audit)
{
    internal async Task<Result<ModuleTrialResponse>> StartAsync(Guid tenantId, string key, ModuleTrialOffer reviewed, CancellationToken ct)
    {
        await features.LockForChangeAsync(tenantId, key, ct);
        await offers.LockOfferAsync(key, ct);
        if (await resolver.CurrentManagerAsync(ct) is not { } actor) return AccessErrors.Wrong;
        var current = (await states.ListAsync(ct)).SingleOrDefault(row => row.Module.Key == key);
        if (current is null) return TenantFeatureErrors.NotFound;
        if (await trials.ExistsAsync(key, ct)) return ModuleTrialErrors.AlreadyUsed;
        if (!calendar.CanTry(current)) return ModuleTrialErrors.NotAllowed;
        var confirmed = calendar.Confirm(current, used: false, current.TrialDays, reviewed);
        if (confirmed.IsFailure) return confirmed.Error;

        var period = confirmed.Value;
        var trial = ModuleTrial.Start(tenantId, key, actor, period.StartedAtUtc, period.Days, period.TimeZoneId, period.EndsOn, period.EndsAtUtc);
        trials.Add(trial);
        var granted = await writer.GrantTrialAsync(trial, ct);
        if (granted.IsFailure) return granted.Error;
        audit.Record(AuditAction.Created, nameof(ModuleTrial), trial.Id, new Dictionary<string, object?>
        {
            ["featureKey"] = key,
            ["endsOn"] = trial.EndsOn,
        });
        return ModuleTrialResponse.From(trial);
    }
}
