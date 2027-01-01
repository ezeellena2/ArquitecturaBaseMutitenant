using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Selección local de Jira acotada al pedido de la organización y a la autorización de Plataforma.</summary>
internal interface IHelpdeskClassificationOptionsReader
{
    Task<HelpdeskClassificationOptionsRow?> ReadAsync(HelpdeskTicketTarget target, Guid authorizationId, CancellationToken ct);
}

/// <summary>Identidad y revisión originales de la selección. No contiene el texto del pedido.</summary>
internal sealed record HelpdeskClassificationOptionsRow(HelpdeskTicketTarget Target, int Revision, HelpdeskRequestType Type,
    HelpdeskClassificationOptions Options)
{
    public override string ToString() => nameof(HelpdeskClassificationOptionsRow);
}
