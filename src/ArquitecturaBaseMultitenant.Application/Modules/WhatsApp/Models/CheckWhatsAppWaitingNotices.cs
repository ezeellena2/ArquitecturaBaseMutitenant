using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Disparo puntual agendado en el transporte RabbitMQ para comprobar y emitir el correo «Chats esperando» (D6) al cumplirse
/// <c>NotifyAfterMinutes</c> en una organización (<paramref name="TenantId"/> con valor) o en Plataforma (<c>null</c>, KAN-472).
/// </summary>
public sealed record CheckWhatsAppWaitingNotices(Guid? TenantId = null) : IQueuedMessage;
