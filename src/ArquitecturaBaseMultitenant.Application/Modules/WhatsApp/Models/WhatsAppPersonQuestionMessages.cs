using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Una pregunta de un empleado para su Asistente. Señala el mensaje del chat y no lleva el texto.</summary>
public sealed record AskWhatsAppPersonQuestion(Guid? TenantId, Guid ChatId, Guid MessageId) : IQueuedMessage;

/// <summary>El turno de la pregunta terminó, bien o mal. El consumidor relee la respuesta y vuelve a autorizar.</summary>
public sealed record DeliverWhatsAppPersonAnswer(Guid? TenantId, Guid AccountId, Guid ChatId, Guid MessageId, Guid PeriodId, Guid PhoneId,
    DateTime AllowedAtUtc, Guid ConversationId, Guid TurnId) : IQueuedMessage
{
    internal LinkedPersonTurn Receipt(Guid organizationId) => new(organizationId, AccountId,
        new(ChatId, MessageId, PeriodId, PhoneId, AllowedAtUtc), MessageId, ConversationId, TurnId);
}

/// <summary>
/// La persona acaba de permitirlo: lo último que escribió vuelve a esperar su turno. Es de Plataforma porque también se permite desde el
/// espacio Personal, que no puede encolar en la organización.
/// </summary>
public sealed record ResumeWhatsAppPersonQuestion(Guid OrganizationId, Guid ChatId, Guid? TenantId = null) : IQueuedMessage;
