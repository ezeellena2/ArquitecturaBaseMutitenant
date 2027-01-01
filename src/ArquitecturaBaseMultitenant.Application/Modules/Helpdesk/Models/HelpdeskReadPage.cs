using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Lista de campos permitidos en canales. Ni la descripción ni los adjuntos salen de la pantalla.</summary>
internal sealed record HelpdeskReadItem(Guid Id, string? Number, HelpdeskRequestType Type, string Title,
    HelpdeskRequestStatus Status, DateTime StatusChangedAtUtc, DateTime CreatedAtUtc, string? RequestedBy)
{
    private bool SystemFailure { get; init; }
    public string Url => SystemFailure ? ReturnUrls.Incident(Id) : ReturnUrls.Request(Id);

    internal static HelpdeskReadItem From(HelpdeskRequestListItemResponse item) =>
        new(item.Id, item.Number, item.Type, item.Title, item.Status, item.StatusChangedAtUtc, item.CreatedAtUtc, item.RequestedBy)
        {
            SystemFailure = item.SystemFailure is not null,
        };

    public override string ToString() => nameof(HelpdeskReadItem);
}

/// <summary>La comparación para la entrega incluye los títulos visibles, los autores y el alcance del recuento.</summary>
internal sealed record HelpdeskReadPage(IReadOnlyList<HelpdeskReadItem> Items, string? NextCursor, bool HasMore,
    int TotalCount, bool TotalCapped, int ClosedRetentionDays, int InactiveRetentionDays, bool HistoryMayBeIncomplete, bool Partial)
{
    internal bool SameContent(HelpdeskReadPage other) =>
        (this with { Items = other.Items }) == other && Items.SequenceEqual(other.Items);

    public override string ToString() => nameof(HelpdeskReadPage);
}
