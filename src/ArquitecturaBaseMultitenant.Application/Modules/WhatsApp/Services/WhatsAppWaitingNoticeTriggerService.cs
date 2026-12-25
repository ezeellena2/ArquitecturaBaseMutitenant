using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Comprueba y emite los avisos «Chats esperando» vencidos al dispararse <see cref="CheckWhatsAppWaitingNotices"/> en RabbitMQ
/// (enmienda 2026-12-08 a ADR 0076, KAN-472), dejando <c>WhatsAppWaitingNoticeJob</c> como respaldo cada 15 minutos.
/// </summary>
internal sealed class WhatsAppWaitingNoticeTriggerService(
    IWhatsAppWaitingNoticeService waitingNotices,
    TimeProvider clock,
    ILogger<WhatsAppWaitingNoticeTriggerService> logger) : IWhatsAppWaitingNoticeTriggerService
{
    public Task<Result> ConsumeAsync(CheckWhatsAppWaitingNotices message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CheckWhatsAppWaitingNotices", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return message.TenantId is not null
                ? waitingNotices.NotifyOrganizationAsync(message, cancellationToken)
                : waitingNotices.NotifyPlatformAsync(message, cancellationToken);
        });
}
