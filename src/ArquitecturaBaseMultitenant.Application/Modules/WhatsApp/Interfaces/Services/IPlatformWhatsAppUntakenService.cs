using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Cuenta cuántas consultas en Plataforma esperan ser tomadas.</summary>
public interface IPlatformWhatsAppUntakenService
{
    /// <summary>Consultas de Plataforma sin tomar.</summary>
    Task<Result<WhatsAppPlatformUntakenResponse>> GetUntakenAsync(CancellationToken cancellationToken);
}
