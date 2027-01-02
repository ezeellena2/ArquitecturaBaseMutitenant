using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// Una pregunta de un empleado para su Asistente. Señala el mensaje del chat y no lleva el texto. Sin mensaje, la persona lo acaba de
/// permitir: lo último que escribió vuelve a esperar su turno.
/// </summary>
public sealed record AskWhatsAppPersonQuestion(Guid? TenantId, Guid ChatId, Guid? MessageId) : IQueuedMessage;

/// <summary>El turno de la pregunta terminó, bien o mal. El consumidor relee la respuesta y vuelve a autorizar.</summary>
public sealed record DeliverWhatsAppPersonAnswer(Guid? TenantId, Guid AccountId, Guid ChatId, Guid MessageId, Guid PeriodId, Guid PhoneId,
    DateTime AllowedAtUtc, Guid ConversationId, Guid TurnId) : IQueuedMessage
{
    /// <summary>La persona borró la conversación mientras se contestaba: no hay respuesta, solo lo que quedó para después de ella.</summary>
    public bool Removed { get; init; }

    internal LinkedPersonTurn Receipt(Guid organizationId) => new(organizationId, AccountId,
        new(ChatId, MessageId, PeriodId, PhoneId, AllowedAtUtc), MessageId, ConversationId, TurnId);
}

/// <summary>
/// Un empleado tocó un botón de lo que le preparó su Asistente. Señala el mensaje del toque: qué propuesta y qué botón quedaron sellados
/// en el chat. Repetirlo no guarda ni contesta otra vez.
/// </summary>
public sealed record SaveWhatsAppAssistantAction(Guid? TenantId, Guid ChatId, Guid MessageId) : IQueuedMessage;

/// <summary>
/// La persona acaba de permitirlo. Es de Plataforma porque también se permite desde el espacio Personal, que no puede encolar en la
/// organización. Solo le deja a esa organización su propia señal.
/// </summary>
public sealed record ResumeWhatsAppPersonQuestion(Guid OrganizationId, Guid ChatId, Guid? TenantId = null) : IQueuedMessage;
