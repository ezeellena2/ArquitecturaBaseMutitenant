using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Models.Roles;

/// <summary>
/// Una persona activa que tiene un rol de organización, con todo lo que le da permisos (B12 de los arreglos de la revisión):
/// sus roles de organización y los de cada empresa activa donde tiene la membresía activa, como los lee la caché de permisos.
/// </summary>
public sealed record RoleHolderRow(Guid UserId, IReadOnlyList<Guid> OrganizationRoleIds,
    IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> CompanyRoleIds)
{
    /// <summary>Todos sus roles, de organización y de empresa.</summary>
    public IEnumerable<Guid> RoleIds => OrganizationRoleIds.Concat(CompanyRoleIds.Values.SelectMany(ids => ids));

    /// <summary>
    /// Lo que le dan sus roles en la organización, con <see cref="Permissions.OrganizationEffective"/>: lo mismo que lee
    /// <c>PermissionService</c> desde la caché. <paramref name="permissionsOf"/> da los permisos de cada rol.
    /// </summary>
    public IReadOnlyList<string> OrganizationEffective(Func<Guid, IEnumerable<string>> permissionsOf) =>
        Permissions.OrganizationEffective(OrganizationRoleIds.SelectMany(permissionsOf),
            CompanyRoleIds.Values.Select(ids => ids.SelectMany(permissionsOf)));
}
