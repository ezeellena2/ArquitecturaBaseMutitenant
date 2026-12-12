namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

public interface IAssistantSpeechClient
{
    bool CanTranscribe(string mediaType);
    Task<AssistantChannelProviderResponse> TranscribeAsync(Stream audio, string mediaType, CancellationToken cancellationToken);
}
