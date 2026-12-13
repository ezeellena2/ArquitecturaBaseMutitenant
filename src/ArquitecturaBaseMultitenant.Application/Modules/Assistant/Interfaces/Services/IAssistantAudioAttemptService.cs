using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

internal interface IAssistantAudioAttemptService
{
    Task<Result<AssistantAudio?>> BeginAsync(AssistantAudio audio, CancellationToken ct);
    Task<Result> FinishAsync(AssistantAudio audio, AssistantChannelProviderResponse outcome, CancellationToken ct);
}
