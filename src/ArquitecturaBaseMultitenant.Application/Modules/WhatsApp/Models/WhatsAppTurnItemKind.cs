namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Los ítems de los turnos de WhatsApp que viven en los chats y sus mensajes (ADR 0080, KAN-705 y KAN-706).</summary>
public enum WhatsAppTurnItemKind
{
    /// <summary>La ráfaga pendiente de un chat, en <c>WhatsAppChats</c>.</summary>
    AssistantBurst,

    /// <summary>Un audio entrante que espera su transcripción, en <c>WhatsAppChatMessages</c>.</summary>
    Transcription,

    /// <summary>Un aviso de una acción que espera su copia a la conversación vinculada, en <c>WhatsAppChatMessages</c>.</summary>
    NoticeCopy,
}
