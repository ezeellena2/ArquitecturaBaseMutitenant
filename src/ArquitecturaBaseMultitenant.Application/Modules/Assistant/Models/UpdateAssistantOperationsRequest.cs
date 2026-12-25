namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record UpdateAssistantOperationsRequest(uint? Version = null,
    Guid? AuthoringModelId = null, Guid? ChannelModelId = null, Guid? DocumentModelId = null, string? SpeechModel = null,
    int TurnTimeoutSeconds = 0, int ProviderTimeoutSeconds = 0, int UploadConcurrencyLimit = 0,
    int UploadQueueLimit = 0, int UploadQueuePerOrganization = 0, int UploadBodyTimeoutSeconds = 0,
    AssistantKeyAction? SpeechKeyAction = null, string? SpeechApiKey = null, string? Reason = null)
{
    public override string ToString() => "UpdateAssistantOperationsRequest { [REDACTED] }";
}
