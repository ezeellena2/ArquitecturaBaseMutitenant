using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public static class WhatsAppAssistantErrors
{
    public static readonly Error ReplyNotAllowed = Error.Validation("WhatsApp.Assistant.ReplyNotAllowed", "This reply is not allowed for the current conversation.");
    public static readonly Error ReplyTooLong = Error.Validation("WhatsApp.Assistant.ReplyTooLong", "This reply exceeds the current inbox limit.");
    public static readonly Error Button = Error.Validation("WhatsApp.Assistant.Button", "The configured buttons cannot be sent.");
}
