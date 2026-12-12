using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.Speech;

internal sealed class DisabledSpeechTranscriber : ISpeechTranscriber
{
    public Task<Result<string>> TranscribeAsync(Stream audio, string mediaType, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<string>(ConversationAgentErrors.Unavailable));
    }
}
