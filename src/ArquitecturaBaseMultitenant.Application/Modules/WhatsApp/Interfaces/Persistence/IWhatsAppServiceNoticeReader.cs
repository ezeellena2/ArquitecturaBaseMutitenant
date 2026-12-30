using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Solo el número de Plataforma y el valor e Id del mismo LoginMethod telefónico verificado de la cuenta.</summary>
internal interface IWhatsAppServiceNoticeReader
{
    Task<WhatsAppServiceNoticeRouteRow?> ReadAsync(Guid userId, CancellationToken ct);
}
