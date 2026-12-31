using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Proyección acotada de un pedido compartido abierto, sin el texto que produjo la coincidencia.</summary>
public sealed record HelpdeskSimilarRow(Guid Id, string? Number, string Title, HelpdeskRequestStatus Status)
{
    public override string ToString() => nameof(HelpdeskSimilarRow);
}
