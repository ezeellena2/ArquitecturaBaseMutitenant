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
    /// <summary>Varios estados a la vez. No se combina con <see cref="Status"/>, que conserva el filtro de un solo valor.</summary>
    public IReadOnlyList<HelpdeskRequestStatus>? Statuses { get; init; }
    public DateTime? CreatedFromUtc { get; init; }
    public DateTime? CreatedToUtc { get; init; }
    public Guid? RequestedByUserId { get; init; }
    public bool OnlyUnseen { get; init; }

    public const string DefaultSort = "-createdAt";
    public static IReadOnlyList<string> SortableFields { get; } = ["createdAt", "title", "type", "status", "number"];
    /// <summary>Campo de la lista blanca, con «-» si va de mayor a menor. Nulo es lo más nuevo primero.</summary>
    public string? Sort { get; init; }

    /// <summary>Las mismas filas visibles sin los filtros elegidos. Desde acá se ubica la última fila de la tanda anterior.</summary>
    public HelpdeskRequestsQuery WithoutFilters() => new(null, null, null, null, null, After, Limit);

    /// <summary>Los estados pedidos, ya validados, o nulo si no se filtra. Open reúne los recibidos y en curso.</summary>
    public HelpdeskRequestStatus[]? SelectedStatuses() => this switch
    {
        { Statuses.Count: > 0 } => [.. Statuses.Distinct()],
        { Status: null } => null,
        { Status: "Open" } => [HelpdeskRequestStatus.Received, HelpdeskRequestStatus.InProgress],
        _ => [Enum.Parse<HelpdeskRequestStatus>(Status)],
    };

    public override string ToString() => nameof(HelpdeskRequestsQuery);
}

public sealed record PlatformHelpdeskQuery
{
    public PlatformHelpdeskQuery(string? search, HelpdeskRequestType? type, string? status, DateTime? createdFromUtc,
        DateTime? createdToUtc, string? after, int? limit, Guid? organizationId, HelpdeskDeliveryState? deliveryState, string? sort,
        IReadOnlyList<HelpdeskRequestStatus>? statuses = null)
    {
        Filters = new(search, type, status, createdFromUtc, createdToUtc, after, limit) { Statuses = statuses };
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
