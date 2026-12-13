using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Registra por separado el inicio y el resultado de una llamada de transcripción.</summary>
internal sealed class AssistantAudioAttemptService(AssistantAudioWriter writer, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<AssistantAudioAttemptService> logger) : IAssistantAudioAttemptService
{
    public Task<Result<AssistantAudio?>> BeginAsync(AssistantAudio audio, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantAudio?>(logger, clock, "BeginAssistantAudioAttempt", () =>
            unitOfWork.ExecuteInTransactionAsync(token => writer.BeginAsync(audio, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishAsync(AssistantAudio audio, AssistantChannelProviderResponse outcome, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "FinishAssistantAudioAttempt", () =>
            unitOfWork.ExecuteInTransactionAsync(token => writer.FinishAsync(audio, outcome, token), CommitPolicy.OnSuccess, ct));
}
