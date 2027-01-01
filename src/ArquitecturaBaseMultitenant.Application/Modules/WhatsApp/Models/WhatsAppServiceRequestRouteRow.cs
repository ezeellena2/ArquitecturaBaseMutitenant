using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Ruta autorizada para un único intento. No se persiste junto con la respuesta.</summary>
public sealed record WhatsAppServiceRequestRouteRow(ServiceRequestReplyKey Key, Guid OutboxId, ServiceRequestContact Contact,
    string PhoneNumberId, string Phone, string Language, DateTime OccurredAtUtc, DateTime DeadlineUtc)
{
    public override string ToString() => nameof(WhatsAppServiceRequestRouteRow);
}
