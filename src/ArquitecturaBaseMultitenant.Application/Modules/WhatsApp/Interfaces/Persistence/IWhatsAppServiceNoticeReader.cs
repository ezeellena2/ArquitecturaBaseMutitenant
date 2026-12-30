using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Solo el número conectado de Plataforma y el teléfono actualmente verificado de la cuenta.</summary>
internal interface IWhatsAppServiceNoticeReader
{
    Task<WhatsAppServiceNoticeRoute?> ReadAsync(Guid userId, CancellationToken ct);
}
