using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Canal opcional para avisos de reglas de respuestas. SendAsync encola en la UoW del llamador.</summary>
public interface IStructuredRecordActionChannel
{
    Task<PagedResult<StructuredActionTemplate>> ListTemplatesAsync(PagedRequest page, CancellationToken ct);
    Task<IReadOnlyList<StructuredActionTemplate>> ListTemplatesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<StructuredActionReach> GetReachAsync(StructuredRecipient recipient, CancellationToken ct);
    Task<StructuredActionReach> LockDocumentOriginAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        Task.FromResult(new StructuredActionReach(false, null));
    Task<bool> LockDocumentOfferAsync(StructuredDocumentOrigin origin, CancellationToken ct) => Task.FromResult(false);
    Task<bool> HasDocumentOfferAsync(Guid conversationId, Guid documentId, CancellationToken ct) => Task.FromResult(false);
    Task<Result> OfferDocumentAsync(StructuredDocumentOffer offer, CancellationToken ct) => Task.FromResult(Result.Success());
    Task<Result<StructuredActionReceipt>> SendAsync(StructuredActionMessage message, CancellationToken ct);
    Task<IReadOnlyList<StructuredActionState>> ReadStatesAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct);
}
