using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// El correo «Chats esperando» (D6): por organización, dentro de su alcance, y para los equipos de operadores de Plataforma. Lo
/// pide la señal de cada espera y, de respaldo, un trabajo periódico, que no trae señal.
/// </summary>
public interface IWhatsAppWaitingNoticeService
{
    /// <summary>La organización del alcance abierto; suspendida o con el módulo apagado no avisa.</summary>
    Task<Result> NotifyOrganizationAsync(CheckWhatsAppWaitingNotices? signal, CancellationToken cancellationToken);
    Task<Result> NotifyPlatformAsync(CheckWhatsAppWaitingNotices? signal, CancellationToken cancellationToken);
}
