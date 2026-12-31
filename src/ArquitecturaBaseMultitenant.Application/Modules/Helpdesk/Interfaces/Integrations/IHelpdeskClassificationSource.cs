using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>
/// Relee el pedido, la organización y el módulo. El permiso de entrega es independiente de clasificar.
/// El servidor cambia la autorización al cambiar actor, período, revisión, destino o alcance de uso.
/// </summary>
internal interface IHelpdeskClassificationSource
{
    Task<HelpdeskClassificationAccess?> ReadAsync(HelpdeskTicketTarget target, CancellationToken ct);
}

/// <summary>Decisión del servidor para un alta concreta. No se comunica al clasificador ni al proveedor.</summary>
internal sealed record HelpdeskClassificationAccess(HelpdeskTicketTarget Target, Guid AuthorizationId,
    bool CanDeliver, bool CanClassify, bool HasQuota, IReadOnlyList<RequestClassificationOption> Priorities,
    IReadOnlyList<RequestClassificationOption> Components)
{
    public override string ToString() => nameof(HelpdeskClassificationAccess);
}
