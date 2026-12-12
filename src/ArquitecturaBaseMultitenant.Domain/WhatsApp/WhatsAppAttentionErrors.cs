using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public static class WhatsAppAttentionErrors
{
    public const string InvalidCode = "WhatsApp.Attention.Invalid";
    public const string NotAssistantModeCode = "WhatsApp.Chat.NotAssistantMode";

    public static readonly Error Invalid = Error.Validation(InvalidCode, "Check this attention setting.");
    public static readonly Error NotAssistantMode = Error.Conflict(NotAssistantModeCode, "The conversation is not in assistant mode.");
}
