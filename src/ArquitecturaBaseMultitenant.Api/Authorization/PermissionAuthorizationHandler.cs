using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Authorization;

namespace ArquitecturaBaseMultitenant.Api.Authorization;

/// <summary>
/// Comprueba permisos actuales del acceso, sin incluirlos en un token de vida larga. Una empresa de la ruta que no es de
/// la organización activa falla con <see cref="CompanyNotFoundReason"/>: responde 404, como la que no existe (E9, CC2).
/// </summary>
internal sealed class PermissionAuthorizationHandler(ICurrentUser currentUser, ITenantContext tenantContext,
    IPermissionService permissions, IPlatformPermissionService platformPermissions, ICompanyService companies)
    : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (currentUser.UserId is not { } userId) return;
        var cancellationToken = context.Resource is HttpContext httpContext
            ? httpContext.RequestAborted
            : CancellationToken.None;

        var granted = requirement.Kind switch
        {
            PermissionKind.Organization => currentUser.Access == Access.Business
                && tenantContext.TenantKind == TenantKind.Business
                && tenantContext.TenantId is not null
                && await HasOrganizationPermissionAsync(userId, requirement, cancellationToken),
            PermissionKind.Company => currentUser.Access == Access.Business
                && tenantContext.TenantKind == TenantKind.Business
                && tenantContext.TenantId is not null
                && context.Resource is HttpContext companyContext
                && TryCompanyId(companyContext, out var companyId)
                // Una lectura por requisito (base de la 12): la alternativa de organización se compara contra lo ya leído.
                && await permissions.HasCompanyRequirementAsync(userId, companyId, requirement.Permission,
                    requirement.OrganizationPermission, cancellationToken),
            PermissionKind.Platform => currentUser.Access == Access.Platform
                && await platformPermissions.HasPermissionAsync(userId, requirement.Permission, cancellationToken),
            _ => false,
        };

        if (granted) context.Succeed(requirement);
        else if (DeniesWithinDeclaredAccess(requirement.Kind)
            && context.Resource is HttpContext resource
            && resource.GetEndpoint()?.Metadata.GetMetadata<PermissionResourceNotFoundAttribute>() is { } hidden)
            context.Fail(new PermissionResourceNotFoundReason(this, hidden.Error));
        else if (requirement.Kind == PermissionKind.Company && currentUser.Access == Access.Business
            && tenantContext.TenantKind == TenantKind.Business && tenantContext.TenantId is not null
            && context.Resource is HttpContext request && TryCompanyId(request, out var company)
            && await companies.GetAsync(company, cancellationToken) is { IsFailure: true, Error.Code: CompanyErrors.NotFoundCode })
            context.Fail(new CompanyNotFoundReason(this));
    }

    private async Task<bool> HasOrganizationPermissionAsync(Guid userId, PermissionRequirement requirement,
        CancellationToken cancellationToken)
    {
        if (requirement.OrganizationPermission is not { } alternative)
            return await permissions.HasPermissionAsync(userId, requirement.Permission, cancellationToken);

        var granted = await permissions.GetOrganizationPermissionsAsync(userId, cancellationToken);
        return granted.Contains(requirement.Permission, StringComparer.Ordinal)
            || granted.Contains(alternative, StringComparer.Ordinal);
    }

    private bool DeniesWithinDeclaredAccess(PermissionKind kind) => kind switch
    {
        PermissionKind.Organization => currentUser.Access == Access.Business
            && tenantContext.TenantKind == TenantKind.Business && tenantContext.TenantId is not null,
        PermissionKind.Platform => currentUser.Access == Access.Platform,
        _ => false,
    };

    private static bool TryCompanyId(HttpContext context, out Guid companyId)
    {
        var raw = context.Request.RouteValues["companyId"]?.ToString();
        return Guid.TryParse(raw, CultureInfo.InvariantCulture, out companyId) && companyId != Guid.Empty;
    }
}
