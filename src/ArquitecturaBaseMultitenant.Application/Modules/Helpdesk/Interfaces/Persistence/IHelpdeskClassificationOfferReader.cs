using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Una propuesta local para una sola alta. Nunca contiene la clave, el título o el detalle.</summary>
internal sealed record HelpdeskClassificationOffer(HelpdeskClassificationOptionsRow Selection,
    OpenRouterUsageScope Current, OpenRouterTariffReading Tariff, bool CanReconcile)
{
    public override string ToString() => nameof(HelpdeskClassificationOffer);
}

/// <summary>Datos autorizados por el servidor antes del intento. Ninguna entrada proviene del formulario.</summary>
internal interface IHelpdeskClassificationOfferReader
{
    Task<HelpdeskClassificationOffer?> FindAsync(HelpdeskTicketTarget target, CancellationToken ct);
    Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct);
}
