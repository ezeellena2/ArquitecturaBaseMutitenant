using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>El Asistente y la página ven las mismas acciones de la persona. Una credencial solo consulta.</summary>
internal sealed class OrganizationModuleResolver(IOrganizationModuleStateReader reader, ICurrentUser user,
    IPermissionService permissions, TimeProvider clock)
{
    internal async Task<Guid?> CurrentManagerAsync(CancellationToken ct) =>
        user is { Access: Access.Business, UserId: { } actor, IntegrationCredentialId: null }
        && await permissions.HasPermissionAsync(actor, Permissions.Modules.Manage, ct) ? actor : null;

    internal async Task<IReadOnlyList<OrganizationModuleResponse>> ListAsync(CancellationToken ct) =>
        (await ResolveAsync(ct)).Rows;

    internal async Task<(Guid? Manager, IReadOnlyList<OrganizationModuleResponse> Rows)> ResolveAsync(CancellationToken ct)
    {
        var manager = await CurrentManagerAsync(ct);
        var data = await reader.ListAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var rows = data.Select(item => OrganizationModuleStatePolicy.Describe(item, nowUtc, manager.HasValue, reader.LocalDate))
            .OfType<OrganizationModuleResponse>().OrderBy(row => row.Name, StringComparer.CurrentCulture)
            .ThenBy(row => row.Key, StringComparer.Ordinal).ToArray();
        return (manager, rows);
    }
}
