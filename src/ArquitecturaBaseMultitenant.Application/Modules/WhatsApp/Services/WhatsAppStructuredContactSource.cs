using System.Collections.ObjectModel;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Los contactos de la bandeja Clientes para las listas de otra área (C12 de la E12), sin teléfono. Hay contactos solo si WhatsApp
/// está prendido para la organización: lo dice <see cref="IFeatureService"/>, que pasa por la regla de la habilitación de cada
/// organización, nunca una lectura propia de sus funcionalidades. Verlos para editar un catálogo pide «Clientes» (KAN-158).
/// </summary>
internal sealed class WhatsAppStructuredContactSource(IFeatureService features, IWhatsAppContactReader contacts,
    IPermissionService permissions, ICurrentUser user) : IStructuredContactSource
{
    public Task<bool> IsAvailableAsync(CancellationToken ct) => features.IsEnabledAsync(WhatsAppFeature.Key, ct);

    // El permiso se mira aunque el canal esté apagado: si se prendiera entre este chequeo y la lectura, la lista no puede salir
    // sin «Clientes».
    public async Task<bool> IsRestrictedForCurrentUserAsync(CancellationToken ct) =>
        user.UserId is not { } userId || !await permissions.HasPermissionAsync(userId, Permissions.WhatsApp.Customers, ct);

    public async Task<StructuredContactPage> ListAsync(StructuredContactQuery query, CancellationToken ct) =>
        await IsAvailableAsync(ct) ? await contacts.ListStructuredAsync(query, ct) : new StructuredContactPage([], 0, ExceedsLimit: false);

    public async Task<StructuredContact?> FindAsync(Guid contactId, CancellationToken ct) =>
        await IsAvailableAsync(ct) ? await contacts.FindStructuredAsync(contactId, ct) : null;

    public async Task<PagedResult<StructuredContact>> ListPageAsync(PagedRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await IsAvailableAsync(ct) ? await contacts.ListStructuredPageAsync(request, ct)
            : PagedResult.Empty<StructuredContact>(request);
    }

    // Nombrar a quien cargó una respuesta no pide «Clientes»: es parte de la respuesta, como en la planilla (E15, B5); la
    // conversación sí pide el permiso de su bandeja (B7).
    public async Task<IReadOnlyDictionary<Guid, string>> ListNamesByIdAsync(IReadOnlyCollection<Guid> contactIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contactIds);
        return contactIds.Count > 0 && await IsAvailableAsync(ct) ? await contacts.ListStructuredNamesByIdAsync(contactIds, ct)
            : ReadOnlyDictionary<Guid, string>.Empty;
    }

    public async Task<IReadOnlyList<StructuredContactName>> ListNamesMatchingAsync(string search, IReadOnlyCollection<Guid> contactIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contactIds);
        return contactIds.Count > 0 && await IsAvailableAsync(ct)
            ? await contacts.ListStructuredNamesMatchingAsync(search, contactIds, ct)
            : [];
    }

    public async Task<PagedResult<StructuredContactTag>> ListTagsAsync(PagedRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await IsAvailableAsync(ct) ? await contacts.ListTagCountsAsync(request, ct)
            : PagedResult.Empty<StructuredContactTag>(request);
    }
}
