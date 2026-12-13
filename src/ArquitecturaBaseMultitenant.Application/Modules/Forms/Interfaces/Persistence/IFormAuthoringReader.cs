using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormAuthoringReader
{
    Task<PagedResult<FormAuthoringFormRow>> ListFormsAsync(PagedRequest page, CancellationToken ct);
    Task<PagedResult<FormAuthoringCatalogRow>> ListCatalogsAsync(PagedRequest page, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListExistingCatalogIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<bool> ExistsAsync(FormAuthoringKind kind, Guid id, CancellationToken ct);
}

public sealed record FormAuthoringFormRow(Guid Id, string Name, string Prefix, FormAudience Audience, string Draft)
{
    public override string ToString() => nameof(FormAuthoringFormRow);
}

public sealed record FormAuthoringCatalogRow(Guid Id, string Name, FormCatalogSource Source, FormCatalogValueType ValueType, string Fields)
{
    public override string ToString() => nameof(FormAuthoringCatalogRow);
}
