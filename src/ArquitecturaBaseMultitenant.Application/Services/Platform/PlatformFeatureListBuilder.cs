using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>La ficha conserva la fila editable para el cliente anterior y muestra aparte la vigencia de todas las vías.</summary>
internal sealed class PlatformFeatureListBuilder(ITenantReader tenants, ITenantFeatureReader features, IFeatureCatalog catalog,
    ModuleTexts texts, IPlatformPermissionService permissions, PlatformAuditWriter audit, IUserRepository users,
    ITimeZoneService zones, TimeProvider clock)
{
    internal async Task<Result<IReadOnlyList<PlatformFeatureResponse>>> ListAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await tenants.FindByIdAsync(tenantId, ct);
        if (tenant is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        var operatorId = audit.CurrentOperatorId();
        var manage = await permissions.HasPermissionAsync(operatorId, PlatformPermissions.Tenants.Manage, ct);
        // La ficha no entra en la organización. El inicio es un instante del historial, en el día del operador.
        var zone = (await users.GetByIdAsync(operatorId, ct))?.TimeZoneId ?? TimeZoneInfo.Utc.Id;
        var grants = (await features.ListAsync(tenantId, ct)).ToLookup(row => row.Key, StringComparer.Ordinal);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return catalog.All.Where(definition => definition.Supports(tenant.Kind)).Select(definition =>
        {
            var rows = grants[definition.Key].ToArray();
            var grant = rows.FirstOrDefault(row => row.Source.IsPlatformManaged());
            var (on, end) = OrganizationModuleStatePolicy.Effective(definition, rows, nowUtc);
            return PlatformFeatureResponse.From(definition.Key, grant?.Enabled ?? definition.DefaultEnabled,
                grant?.Source ?? TenantFeatureSource.Plan, grant?.ExpiresOn, grant?.Version ?? 0) with
            {
                Name = texts.Name(definition.Key, CultureInfo.CurrentUICulture),
                On = on,
                EndsOn = end,
                ApprovedVersion = ActiveVersion(TenantFeatureSource.Approved),
                SelfTrialVersion = ActiveVersion(TenantFeatureSource.SelfTrial),
                Rows = rows.Select(row => new PlatformModuleSourceResponse(
                    OrganizationModuleStatePolicy.DescribeSource(row.Source), row.IsEnabledAt(nowUtc),
                    row.EnabledSinceUtc is { } since ? DateOnly.FromDateTime(zones.ConvertToLocal(since, zone)) : null,
                    // Al apagar antes, la fecha pactada queda en la base y ya no describe el fin de la vía.
                    row.EndedAtUtc is null ? row.ExpiresOn : null)).ToArray(),
                Can = OrganizationModuleStatePolicy.SheetActions(manage, tenant.Status, on),
            };

            uint? ActiveVersion(TenantFeatureSource source) =>
                rows.FirstOrDefault(row => row.Source == source && row.IsEnabledAt(nowUtc))?.Version;
        }).ToArray();
    }
}
