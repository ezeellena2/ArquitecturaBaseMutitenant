using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>
/// Sin el módulo de definiciones estructuradas instalado, la fuente informa que no está disponible y devuelve colecciones vacías:
/// tampoco hay versiones retiradas, así que el canal no retira nada.
/// </summary>
internal sealed class DisabledStructuredFormSource : IStructuredFormSource
{
    public Task<bool> IsAvailableAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }

    public Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(page);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(PagedResult.Empty<StructuredFormChoice>(page));
    }

    public Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<StructuredSendableForm?>(null);
    }

    public Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    public Task<StructuredRetiredVersions> ListRetiredVersionsAsync(Guid definitionId, Guid? after, int limit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(StructuredRetiredVersions.None);
    }
}
