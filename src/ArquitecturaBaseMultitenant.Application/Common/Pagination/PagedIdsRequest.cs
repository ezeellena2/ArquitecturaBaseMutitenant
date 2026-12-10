namespace ArquitecturaBaseMultitenant.Application.Common.Pagination;

/// <summary>Consulta paginada que puede limitarse a identidades conocidas para recuperar sus nombres.</summary>
public abstract record PagedIdsRequest : PagedRequest
{
    public IReadOnlyList<Guid>? Ids { get; init; }
}
