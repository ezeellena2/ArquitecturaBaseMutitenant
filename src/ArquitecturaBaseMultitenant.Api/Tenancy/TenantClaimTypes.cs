using System.Globalization;
using System.Security.Claims;

namespace ArquitecturaBaseMultitenant.Api.Tenancy;

/// <summary>Únicas claims que describen el acceso activo de una sesión.</summary>
public static class TenantClaimTypes
{
    public const string Access = "access";
    public const string TenantId = "tenant_id";
    internal const string IntegrationCredentialId = "integration_credential_id";
    public const string TenantKind = "tenant_kind";

    /// <summary>
    /// Con qué revisión de los datos de la organización se entró (E10-H, K1). Va solo en el acceso de empresa y solo si no es 0.
    /// </summary>
    public const string TenantRevision = "tenant_revision";

    /// <summary>La revisión de una sesión: 0, la de unos datos que nunca se movieron, si no lleva el claim o no se entiende.</summary>
    internal static int ReadTenantRevision(ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(TenantRevision), NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
            ? revision
            : 0;
}
