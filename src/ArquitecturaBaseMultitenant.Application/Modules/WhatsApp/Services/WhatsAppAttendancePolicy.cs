using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Quién puede recibir un chat de una bandeja (B12, KAN-86): una cuenta activa, no suspendida en toda la plataforma, que en la
/// organización es miembro activo con «whatsapp.customers» o «whatsapp.internal» según la bandeja y, en Plataforma, un operador
/// con «platform.whatsapp.attend». Lo usan las opciones de «Pasar a» y el pase mismo, así nunca deciden distinto. En la
/// organización lee a todos de una vez, en un número fijo de consultas, con lo efectivo de sus roles
/// (<c>RoleHolderRow.OrganizationEffective</c>, lo mismo que lee la caché de permisos), y sin caché: el pase
/// lo decide bajo el lock de la persona con lo que quedó confirmado. Las cuentas se leen por los puertos del núcleo.
/// </summary>
internal sealed class WhatsAppAttendancePolicy(IUserStatusReader accounts, IRoleReader roles, IPlatformPermissionService platformPermissions)
{
    internal async Task<bool> CanAttendAsync(Guid userId, WhatsAppInbox? inbox, CancellationToken ct) =>
        (await ListAttendantsAsync([userId], inbox, ct)).Contains(userId);

    /// <summary>De esas cuentas, las que pueden atender la bandeja (<c>inbox</c> nulo: las consultas de Plataforma).</summary>
    internal async Task<IReadOnlySet<Guid>> ListAttendantsAsync(IReadOnlyCollection<Guid> userIds, WhatsAppInbox? inbox, CancellationToken ct)
    {
        var active = await accounts.ListActiveAsync(userIds, ct);
        if (active.Count == 0) return new HashSet<Guid>();
        if (inbox is not { } box)
        {
            // Los operadores de Plataforma son pocos (el personal de la plataforma): cada uno con su lectura de siempre.
            var operators = new HashSet<Guid>();
            foreach (var userId in active)
                if (await platformPermissions.HasPermissionAsync(userId, PlatformPermissions.WhatsApp.Attend, ct)) operators.Add(userId);
            return operators;
        }

        var permission = WhatsAppMemberAccessObserver.AttendPermission(box);
        var members = await roles.ListActiveMembersAsync(active, ct);
        var granted = await roles.ListPermissionsByRoleAsync([.. members.SelectMany(member => member.RoleIds).Distinct()], ct);
        return members.Where(member => member.OrganizationEffective(roleId => granted.GetValueOrDefault(roleId) ?? [])
                .Contains(permission, StringComparer.Ordinal))
            .Select(member => member.UserId).ToHashSet();
    }
}
