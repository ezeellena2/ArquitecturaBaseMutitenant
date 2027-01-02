using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>El Asistente y la página ven las mismas acciones, precios y topes de la persona. Una credencial solo consulta.</summary>
internal sealed class OrganizationModuleResolver(IOrganizationModuleStateReader reader, ICurrentUser user, ITenantContext tenant,
    IPermissionService permissions, ModuleCalendarPolicy calendar, ModuleOfferBuilder offers, ModuleLimitResolver limits, TimeProvider clock)
{
    internal async Task<Guid?> CurrentManagerAsync(CancellationToken ct) =>
        user is { Access: Access.Business, UserId: { } actor, IntegrationCredentialId: null }
        && await permissions.HasPermissionAsync(actor, Permissions.Modules.Manage, ct) ? actor : null;

    /// <summary>Lo que se muestra, con los topes que rigen hoy leídos en un solo lote.</summary>
    internal async Task<IReadOnlyList<OrganizationModuleResponse>> ListAsync(CancellationToken ct)
    {
        var rows = (await ResolveAsync(ct)).Rows;
        var keys = rows.ToDictionary(row => row.Key, row => limits.KeysOf(row.Key), StringComparer.Ordinal);
        var ceilings = await limits.ResolveManyAsync([.. keys.Values.SelectMany(item => item)], tenant.RequiredTenantId, ct);
        return [.. rows.Select(row => row with { Limits = offers.Limits(keys[row.Key].Select(key => ceilings[key])) })];
    }

    /// <summary>El estado y las acciones, sin los topes: es lo que vuelve a leer una escritura bajo sus bloqueos.</summary>
    internal async Task<(Guid? Manager, IReadOnlyList<OrganizationModuleResponse> Rows)> ResolveAsync(CancellationToken ct)
    {
        var manager = await CurrentManagerAsync(ct);
        var data = await reader.ListAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var rows = data.Select(item => Describe(item, nowUtc, manager.HasValue))
            .OfType<OrganizationModuleResponse>().OrderBy(row => row.Name, StringComparer.CurrentCulture)
            .ThenBy(row => row.Key, StringComparer.Ordinal).ToArray();
        return (manager, rows);
    }

    private OrganizationModuleResponse? Describe(OrganizationModuleStateRow item, DateTime nowUtc, bool manage)
    {
        if (OrganizationModuleStatePolicy.Describe(item, nowUtc, manage, reader.LocalDate) is not { } row) return null;
        // El precio es de la oferta: lo que dejó de ofrecerse no publica uno.
        if (item.Offered) row = row with { CurrentPrice = offers.Price(item.CurrentPrice), NextPrice = offers.Price(item.NextPrice) };
        if (!manage || calendar.Preview(item, item.Trial is not null, item.TrialDays) is not { } preview) return row;
        return row with
        {
            TrialOffer = new(preview.Today, preview.Offer.Days, preview.Offer.TimeZoneId, preview.Offer.EndsOn),
            Can = [.. row.Can, "trial"],
        };
    }
}
