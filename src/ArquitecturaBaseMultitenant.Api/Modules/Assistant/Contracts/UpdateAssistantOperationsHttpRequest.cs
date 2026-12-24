using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;

public sealed record UpdateAssistantOperationsHttpRequest
{
    public uint? Version { get; init; }
    public Guid? AuthoringModelId { get; init; }
    public Guid? ChannelModelId { get; init; }
    public Guid? DocumentModelId { get; init; }
    public string? SpeechModel { get; init; }
    public int TurnTimeoutSeconds { get; init; }
    public int ProviderTimeoutSeconds { get; init; }
    public int UploadConcurrencyLimit { get; init; }
    public int UploadQueueLimit { get; init; }
    public int UploadQueuePerOrganization { get; init; }
    public int UploadBodyTimeoutSeconds { get; init; }
    public AssistantKeyAction? SpeechKeyAction { get; init; }
    public string? SpeechApiKey { get; init; }
    public string? Reason { get; init; }
    public override string ToString() => "UpdateAssistantOperationsHttpRequest { [REDACTED] }";
}
