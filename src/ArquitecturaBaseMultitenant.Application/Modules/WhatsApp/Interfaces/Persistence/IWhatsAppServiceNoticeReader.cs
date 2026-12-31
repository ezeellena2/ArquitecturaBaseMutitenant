using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Solo el número de Plataforma y el valor e Id del mismo LoginMethod telefónico verificado de la cuenta.</summary>
public interface IWhatsAppServiceNoticeReader
{
    Task<WhatsAppServiceNoticeRouteRow?> ReadAsync(Guid userId, CancellationToken ct);

    /// <summary>La respuesta llega sin organización activa y solo admite el método verificado al recibirla.</summary>
    Task<WhatsAppServiceNoticeRouteRow?> ReadForReplyAsync(Guid userId, Guid methodId, CancellationToken ct) =>
        ReadAsync(userId, ct);
}
