using Microsoft.AspNetCore.Authorization;

namespace ArquitecturaBaseMultitenant.Api.Authorization;

/// <summary>Distingue permisos de organización, empresa y Plataforma al autorizar una ruta.</summary>
internal enum PermissionKind
{
    Organization,
    Company,
    Platform,
}

/// <summary>
/// Exige el permiso del alcance indicado. Si hay una alternativa de organización, cualquiera de los dos alcanza.
/// </summary>
internal sealed record PermissionRequirement(PermissionKind Kind, string Permission,
    string? OrganizationPermission = null) : IAuthorizationRequirement;
