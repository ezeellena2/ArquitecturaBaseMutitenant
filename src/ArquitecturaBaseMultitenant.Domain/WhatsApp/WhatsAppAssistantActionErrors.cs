using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public static class WhatsAppAssistantActionErrors
{
    public static readonly Error NotFound = Error.NotFound("WhatsApp.AssistantAction.NotFound", "Assistant action not found.");
}
