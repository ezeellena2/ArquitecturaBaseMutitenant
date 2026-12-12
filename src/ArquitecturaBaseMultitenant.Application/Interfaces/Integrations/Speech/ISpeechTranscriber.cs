using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech;

public interface ISpeechTranscriber
{
    Task<Result<string>> TranscribeAsync(Stream audio, string mediaType, CancellationToken ct);

    Task<Result<string>> TranscribeAsync(SpeechTranscriptionWork work, Stream audio, string mediaType, CancellationToken ct) =>
        TranscribeAsync(audio, mediaType, ct);
}

/// <summary>Identidad del efecto, asignada por el módulo que guarda el audio.</summary>
public sealed record SpeechTranscriptionWork(Guid OperationId, Guid ChannelId, Guid MessageId);
