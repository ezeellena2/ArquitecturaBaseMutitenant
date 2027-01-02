using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Lo que puede hacer quien consulta un formulario o un catálogo, para que las respuestas de lectura digan qué ofrecer. Decide cada
/// escritura su propio servicio.
/// </summary>
internal sealed class FormReaderAccessResolver(IPermissionService permissions, ICurrentUser user, FormIconAvailability icons)
{
    public Guid? UserId => user.UserId;

    public async Task<IReadOnlyCollection<string>> GrantedAsync(CancellationToken ct) =>
        user.UserId is { } me ? await permissions.GetOrganizationPermissionsAsync(me, ct) : [];

    public async Task<bool> HasAsync(string permission, CancellationToken ct) =>
        user.UserId is { } me && await permissions.HasPermissionAsync(me, permission, ct);

    /// <summary>El emoji se edita en la aplicación: una credencial externa no recibe la señal aunque tenga el permiso.</summary>
    public bool OffersIconEditing(bool canManage) => icons.EditingEnabled && canManage && user.IntegrationCredentialId is null;
}
