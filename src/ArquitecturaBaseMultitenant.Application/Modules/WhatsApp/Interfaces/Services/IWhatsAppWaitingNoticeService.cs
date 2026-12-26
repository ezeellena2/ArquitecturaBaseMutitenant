using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>
/// El correo «Chats esperando» (D6): por organización, dentro de su alcance, y para los equipos de operadores de Plataforma. Lo
/// piden las señales de espera y recuperación.
/// </summary>
public interface IWhatsAppWaitingNoticeService
{
    /// <summary>
    /// Deja una señal dentro de la organización actual para revisar sus esperas vencidas. Con <paramref name="rearm"/> agenda también lo que
    /// todavía no vence y la fecha del Asistente.
    /// </summary>
    Task<Result> RequestReviewAsync(bool rearm, CancellationToken cancellationToken);

    /// <summary>La organización del alcance abierto; suspendida o con el módulo apagado no avisa.</summary>
    Task<Result> NotifyOrganizationAsync(CheckWhatsAppWaitingNotices? signal, CancellationToken cancellationToken);
    Task<Result> NotifyPlatformAsync(CheckWhatsAppWaitingNotices? signal, CancellationToken cancellationToken);
}
