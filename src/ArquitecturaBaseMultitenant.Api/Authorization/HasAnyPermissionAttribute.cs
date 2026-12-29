using Microsoft.AspNetCore.Authorization;

namespace ArquitecturaBaseMultitenant.Api.Authorization;

/// <summary>Exige uno de dos permisos de la misma organización. La operación decide qué recurso se puede ver.</summary>
public sealed class HasAnyPermissionAttribute(string permission, string alternative)
    : AuthorizeAttribute(PermissionPolicyProvider.AnyOrganizationPrefix + permission
        + PermissionPolicyProvider.OrganizationAlternativeSeparator + alternative)
{
    public string Permission { get; } = permission;

    public string Alternative { get; } = alternative;
}
