using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Los operadores que pueden integrar un equipo de Plataforma o recibir una consulta: cuentas operadoras activas.</summary>
internal sealed class PlatformWhatsAppOperatorResolver(IPlatformAccountReader accounts, LoginMethodAvailabilityPolicy availability,
    IPlatformOperatorDisplayReader operators, TimeProvider clock)
{
    internal async Task<PagedResult<WhatsAppReferenceResponse>> ListOptionsAsync(PagedRequest request, CancellationToken ct)
    {
        var page = await accounts.ListAsync(new ListPlatformAccountsRequest
        {
            Page = request.Page,
            PageSize = request.PageSize,
            Search = request.Search,
            Kind = PlatformAccountKind.Operator,
            State = PlatformAccountState.Active,
        }, await availability.SignInTypesAsync(ct), clock.GetUtcNow().UtcDateTime, ct);
        return page.Map(account => new WhatsAppReferenceResponse(account.Id, Label(account.DisplayName, account.PrimaryEmail)));
    }

    internal static string Label(string? displayName, Email? email) =>
        string.IsNullOrWhiteSpace(displayName) ? email?.DisplayValue ?? string.Empty : displayName;

    /// <summary>
    /// Si todas esas cuentas son operadoras activas, las mismas que muestra la ficha del equipo (KAN-61), en una sola
    /// lectura: corre con el lock global de operadores tomado, que no se retiene una ida a la base por cada integrante.
    /// </summary>
    internal async Task<bool> AreOperatorsAsync(IEnumerable<Guid> accountIds, CancellationToken ct)
    {
        Guid[] distinct = [.. accountIds.Distinct()];
        var found = await operators.ListAsync(distinct, ct);
        return found.Select(row => row.UserId).Distinct().Count() == distinct.Length;
    }
}
