using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>Sin canal instalado no hay chat ni plantillas que se puedan elegir.</summary>
internal sealed class DisabledStructuredRecordActionChannel : IStructuredRecordActionChannel
{
    public Task<PagedResult<StructuredActionTemplate>> ListTemplatesAsync(PagedRequest page, CancellationToken ct) =>
        Task.FromResult(PagedResult.Empty<StructuredActionTemplate>(page));

    public Task<IReadOnlyList<StructuredActionTemplate>> ListTemplatesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StructuredActionTemplate>>([]);

    public Task<StructuredActionReach> GetReachAsync(StructuredRecipient recipient, CancellationToken ct) =>
        Task.FromResult(new StructuredActionReach(HasChat: false, WindowOpenUntilUtc: null));

    public Task<Result<StructuredActionReceipt>> SendAsync(StructuredActionMessage message, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredActionReceipt>(StructuredActionErrors.NoConversation));

    public Task<IReadOnlyList<StructuredActionState>> ReadStatesAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StructuredActionState>>([]);
}
