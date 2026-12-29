using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Authorization;

/// <summary>Resuelve las tres clases de políticas de permiso y delega las demás al proveedor de ASP.NET Core.</summary>
internal sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public const string OrganizationPrefix = "permission:";
    public const string AnyOrganizationPrefix = "any-organization-permission:";
    public const string CompanyPrefix = "company-permission:";
    public const string PlatformPrefix = "platform-permission:";

    /// <summary>Separa el permiso principal de la alternativa de organización.</summary>
    public const char OrganizationAlternativeSeparator = '|';

    internal static string CompanyPolicy(string permission, string? organizationPermission) =>
        organizationPermission is null
            ? CompanyPrefix + permission
            : CompanyPrefix + permission + OrganizationAlternativeSeparator + organizationPermission;

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(AnyOrganizationPrefix, StringComparison.Ordinal))
        {
            if (policyName[AnyOrganizationPrefix.Length..].Split(OrganizationAlternativeSeparator) is not [var first, var second]
                || !Permissions.OrganizationScoped.Contains(first, StringComparer.Ordinal)
                || !Permissions.OrganizationScoped.Contains(second, StringComparer.Ordinal))
                return null;

            return BuildPolicy(new(PermissionKind.Organization, first, second));
        }

        var (prefix, kind) = policyName.StartsWith(OrganizationPrefix, StringComparison.Ordinal)
            ? (OrganizationPrefix, PermissionKind.Organization)
            : policyName.StartsWith(CompanyPrefix, StringComparison.Ordinal)
                ? (CompanyPrefix, PermissionKind.Company)
                : policyName.StartsWith(PlatformPrefix, StringComparison.Ordinal)
                    ? (PlatformPrefix, PermissionKind.Platform)
                    : (string.Empty, (PermissionKind?)null);

        if (kind is null) return await base.GetPolicyAsync(policyName);

        var permission = policyName[prefix.Length..];
        string? organizationPermission = null;
        var separator = permission.IndexOf(OrganizationAlternativeSeparator, StringComparison.Ordinal);
        if (kind == PermissionKind.Company && separator >= 0)
        {
            organizationPermission = permission[(separator + 1)..];
            permission = permission[..separator];
        }

        return BuildPolicy(new(kind.Value, permission, organizationPermission));
    }

    private static AuthorizationPolicy BuildPolicy(PermissionRequirement requirement) =>
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(requirement)
            .Build();
}
