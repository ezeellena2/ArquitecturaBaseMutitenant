using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Los chats sin tomar de cada bandeja de la organización que la persona puede atender (CC09).</summary>
public interface IWhatsAppUntakenService
{
    Task<Result<WhatsAppUntakenResponse>> GetUntakenAsync(CancellationToken cancellationToken);
}
