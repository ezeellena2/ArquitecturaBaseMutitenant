using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Opciones locales autorizadas para esa revisión. Sin autorización se conserva la entrega sin clasificar.</summary>
internal interface IHelpdeskClassificationCatalog
{
    Task<HelpdeskClassificationOptions?> FindAsync(HelpdeskTicketTarget target, int revision, HelpdeskRequestType type,
        CancellationToken ct);
}

/// <summary>La autorización corresponde al intento de Plataforma y cambia si varía el origen o el destino.</summary>
internal sealed record HelpdeskClassificationOptions(Guid AuthorizationId,
    IReadOnlyList<RequestClassificationOption> Priorities, IReadOnlyList<RequestClassificationOption> Components)
{
    public override string ToString() => nameof(HelpdeskClassificationOptions);
}
