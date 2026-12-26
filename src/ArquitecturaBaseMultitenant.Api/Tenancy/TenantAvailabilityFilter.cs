using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ArquitecturaBaseMultitenant.Api.Tenancy;

/// <summary>
/// La compuerta de una organización en mantenimiento, con su base caída o con una sesión de antes del traslado (E10-H, K1).
/// Alcanza a todo su acceso de empresa. Corre cuando el pedido ya está autorizado, así un 401, un 403 o un 404 responden como
/// siempre, y antes de la idempotencia, los lugares de subida, el cuerpo y la acción: lo que rechaza no hizo nada ni gastó su clave.
/// </summary>
public sealed class TenantAvailabilityFilter(ICurrentUser currentUser, ITenantContext tenant, ITenantAvailability availability,
    ITenantReader tenants) : IAsyncAuthorizationFilter
{
    /// <summary>Después del <c>AccessFilter</c> de cada controller (orden 0).</summary>
    public const int Order = 1;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (currentUser.Access != Access.Business || tenant.TenantId is not { } tenantId || IsExempt(context.ActionDescriptor)) return;

        var http = context.HttpContext;
        var current = await availability.GetAsync(tenantId, http.RequestAborted);
        if (current.RejectionFor(TenantClaimTypes.ReadTenantRevision(http.User)) is not { } error) return;
        context.Result = FilterProblemResult.From(http, await error.WithOrganizationAsync(tenantId, tenants, http.RequestAborted));
    }

    /// <summary>Las acciones que pueden responder así, para el contrato: las que admiten el acceso de empresa, menos las exceptuadas.</summary>
    internal static bool Covers(ActionDescriptor action)
    {
        var declared = action.EndpointMetadata.OfType<AccessAttribute>().ToArray();
        return declared.Length > 0 && declared.All(access => access.Allowed.Contains(Access.Business)) && !IsExempt(action);
    }

    private static bool IsExempt(ActionDescriptor action) =>
        action.EndpointMetadata.OfType<IgnoresTenantAvailabilityAttribute>().Any();
}
