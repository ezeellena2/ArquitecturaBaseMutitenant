using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Filtros de la bandeja de la organización. El texto buscado puede revelar un pedido privado.</summary>
public sealed record HelpdeskRequestsQuery : CursorRequest
{
    public string? Search { get; init; }

    public HelpdeskRequestsQuery(string? search, HelpdeskRequestType? type, string? status, DateTime? createdFromUtc,
        DateTime? createdToUtc, string? after, int? limit, Guid? requestedByUserId = null, bool onlyUnseen = false)
    {
        Search = search;
        Type = type;
        Status = status;
        CreatedFromUtc = createdFromUtc;
        CreatedToUtc = createdToUtc;
        After = after;
        Limit = limit ?? DefaultLimit;
        RequestedByUserId = requestedByUserId;
        OnlyUnseen = onlyUnseen;
    }

    public HelpdeskRequestType? Type { get; init; }
    public string? Status { get; init; }
    public DateTime? CreatedFromUtc { get; init; }
    public DateTime? CreatedToUtc { get; init; }
    public Guid? RequestedByUserId { get; init; }
    public bool OnlyUnseen { get; init; }

    public override string ToString() => nameof(HelpdeskRequestsQuery);
}

public sealed record PlatformHelpdeskQuery
{
    public PlatformHelpdeskQuery(string? search, HelpdeskRequestType? type, string? status, DateTime? createdFromUtc,
        DateTime? createdToUtc, string? after, int? limit, Guid? organizationId, HelpdeskDeliveryState? deliveryState, string? sort)
    {
        Filters = new(search, type, status, createdFromUtc, createdToUtc, after, limit);
        OrganizationId = organizationId;
        DeliveryState = deliveryState;
        Sort = sort ?? "-receivedAt";
    }

    public HelpdeskRequestsQuery Filters { get; }
    public Guid? OrganizationId { get; init; }
    // Solo el catálogo relee una fila y restringe los títulos buscables. La API conserva sus filtros.
    public Guid? RequestId { get; internal init; }
    public bool HidePrivateTitles { get; internal init; }
    public HelpdeskDeliveryState? DeliveryState { get; init; }
    public string Sort { get; init; }
    public override string ToString() => nameof(PlatformHelpdeskQuery);
}
