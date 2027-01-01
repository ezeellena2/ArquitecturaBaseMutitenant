using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Una propuesta local para una sola alta. Nunca contiene la clave, el título o el detalle.</summary>
internal sealed record HelpdeskClassificationOfferRow(HelpdeskClassificationOptionsRow Selection,
    OpenRouterUsageScope Current, OpenRouterTariffReading Tariff, bool CanReconcile)
{
    public override string ToString() => nameof(HelpdeskClassificationOfferRow);
}

/// <summary>Lectura local del comprobante para verificar su autorización y el intento al que pertenece.</summary>
internal sealed record HelpdeskClassificationReceiptRow(OpenRouterReceiptReading Reading)
{
    public override string ToString() => nameof(HelpdeskClassificationReceiptRow);
}

/// <summary>Datos autorizados por el servidor antes del intento. Ninguna entrada proviene del formulario.</summary>
internal interface IHelpdeskClassificationOfferReader
{
    Task<HelpdeskClassificationOfferRow?> FindAsync(HelpdeskTicketTarget target, CancellationToken ct);
    Task<HelpdeskClassificationReceiptRow?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct);
}
