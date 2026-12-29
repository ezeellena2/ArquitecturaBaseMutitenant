using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Resultados del asistente que cada canal interpreta sin depender del proveedor.</summary>
public static class ConversationAgentErrors
{
    public const string UnavailableCode = "Conversation.Agent.Unavailable";

    public const string NotFoundCode = "Assistant.Agent.NotFound";
    public const string NameDuplicateCode = "Assistant.Agent.NameDuplicate";
    public const string PrimaryRequiredCode = "Assistant.Agent.PrimaryRequired";

    public const string MonthlyLimitReachedCode = "Conversation.Agent.MonthlyLimitReached";
    public const string RetryableCode = "Conversation.Agent.Retryable";
    public const string UncertainCode = "Conversation.Agent.Uncertain";
    public const string ProviderFailedCode = "Conversation.Agent.ProviderFailed";
    public const string NoActionCode = "Conversation.Agent.NoAction";

    public static readonly Error Unavailable = Error.ServiceUnavailable(UnavailableCode,
        "The conversation service is unavailable.");

    // Son resultados del port de canal. WhatsApp los traduce a sus motivos públicos y aplica su estado vigente.
    public static readonly Error MonthlyLimitReached = Error.TooManyRequests(MonthlyLimitReachedCode, "The monthly AI limit was reached.");
    public static readonly Error Retryable = Error.Conflict(RetryableCode, "The turn is still in progress.");
    public static readonly Error Uncertain = Error.ServiceUnavailable(UncertainCode, "The turn may have reached the provider without a usable response.");
    public static readonly Error ProviderFailed = Error.ServiceUnavailable(ProviderFailedCode, "A reply could not be prepared.");
    public static readonly Error NoAction = Error.Conflict(NoActionCode, "The proposal was discarded without taking action.");

    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "We couldn't find the assistant.");
    public static readonly Error NameDuplicate = Error.Validation(NameDuplicateCode, "There's already an assistant with that name.");
    public static readonly Error PrimaryRequired = Error.Conflict(PrimaryRequiredCode, "The main assistant can't be deactivated.");
}
