using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Services.Roles;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Si quien pide puede actuar sobre una persona (ADR 0061), con lo leído y sin bloqueos, igual para todas las acciones de Usuarios:
/// tener todo lo que le dan sus roles, en cada lugar. Sobre uno mismo, siempre. La ruta lo vuelve a decidir al guardar.
/// </summary>
internal sealed class MemberActionPolicy(RoleActionResolver roles, ICurrentUser currentUser)
{
    internal bool IsSelf(OrganizationUserRow target) => target.UserId is { } userId && userId == currentUser.UserId;

    /// <summary>Se leen solo los permisos de los roles de esa persona.</summary>
    internal async Task<bool> CanActOnAsync(PermissionsByPlace held, OrganizationUserRow target, CancellationToken cancellationToken)
    {
        var self = IsSelf(target);
        if (self) return true;
        var permissions = await roles.ListPermissionsAsync(Assignments(target).Select(row => row.RoleId), cancellationToken);
        var organization = target.Roles.SelectMany(role => PermissionsOf(role.Id));
        var byCompany = target.Companies.ToDictionary(company => company.CompanyId,
            company => company.Roles.SelectMany(role => PermissionsOf(role.Id)));
        return OrganizationDelegationPolicy.CanActOn(self, held, PermissionsByPlace.Of(organization, byCompany));

        IEnumerable<string> PermissionsOf(Guid roleId) => permissions.GetValueOrDefault(roleId) ?? [];
    }

    internal static IEnumerable<(Guid RoleId, Guid? CompanyId)> Assignments(OrganizationUserRow? row) => row is null ? []
        : row.Roles.Select(role => (role.Id, (Guid?)null))
            .Concat(row.Companies.SelectMany(company => company.Roles.Select(role => (role.Id, (Guid?)company.CompanyId))));

    /// <summary>Un invitado, con la invitación vigente o vencida: lo que tiene guardado no vale hasta que acepte.</summary>
    internal static bool IsInvited(OrganizationUserRow row) => row.State is OrganizationUserState.Invited or OrganizationUserState.Expired;
}
