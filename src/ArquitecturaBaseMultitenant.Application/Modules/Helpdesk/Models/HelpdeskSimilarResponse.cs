using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Hasta tres coincidencias sin descripción, autor, capturas ni términos de búsqueda.</summary>
public sealed record HelpdeskSimilarResponse(IReadOnlyList<HelpdeskSimilarItem> Items)
{
    public const int MaxItems = 3;

    public override string ToString() => nameof(HelpdeskSimilarResponse);
}

public sealed record HelpdeskSimilarItem(Guid Id, string? Number, string Title, HelpdeskRequestStatus Status)
{
    public override string ToString() => nameof(HelpdeskSimilarItem);
}
