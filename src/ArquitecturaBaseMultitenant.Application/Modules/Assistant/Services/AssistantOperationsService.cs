using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Lee y actualiza la política de funcionamiento del Asistente devolviendo la versión exacta del guardado sin releer la base.</summary>
internal sealed class AssistantOperationsService(IAssistantOperationsReader reader, AssistantOperationsWriter writer,
    IRequestValidator validator, IUnitOfWork unitOfWork, IAssistantModelReader models, IOptions<AssistantOptions> startup,
    IOptions<AssistantSpeechOptions> speech, IAssistantSpeechKeyProtector protector, ILogger<AssistantOperationsService> logger, TimeProvider clock)
    : IAssistantOperationsService
{
    public Task<Result<AssistantOperationsResponse>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<AssistantOperationsResponse>(logger, clock, "AssistantOperationsGet", async () =>
        {
            var current = await reader.ReadAsync(ct);
            var unreadable = await reader.IsSpeechKeyUnreadableAsync(ct);
            return await AttachEvaluatedAsync(current with { IsSpeechKeyUnreadable = unreadable }, ct);
        });

    public Task<Result<AssistantOperationsResponse>> UpdateAsync(UpdateAssistantOperationsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantOperationsResponse>(logger, clock, "AssistantOperationsUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var result = await unitOfWork.ExecuteInTransactionAsync(token => writer.UpdateAsync(request, token), CommitPolicy.OnSuccess, ct);
            if (result.IsFailure) return result.Error;
            reader.Invalidate();
            var saved = result.Value;
            var unreadable = saved.EncryptedSpeechApiKey is { } cipher && !protector.CanUnprotectSpeech(cipher);
            var current = AssistantOperationsResponse.Project(saved.Version, saved.Operations!, true,
                saved.EncryptedSpeechApiKey is not null, saved.MaskedSpeechKeySuffix, saved.HasSpeechKeyOverride,
                speech.Value.ApiKey, unreadable);
            return await AttachEvaluatedAsync(current, ct);
        });

    /// <summary>Completa qué modelo está evaluado para cada tarea según la configuración de arranque.</summary>
    private async Task<AssistantOperationsResponse> AttachEvaluatedAsync(AssistantOperationsResponse current, CancellationToken ct)
    {
        var catalog = await models.ListAllAsync(ct);
        return current with
        {
            EvaluatedAuthoringModelId = Find(startup.Value.Authoring.ProviderModelId),
            EvaluatedChannelModelId = Find(startup.Value.Channel.ProviderModelId),
            EvaluatedDocumentModelId = Find(startup.Value.Documents.ProviderModelId),
        };

        Guid? Find(string? providerModelId) => catalog.SingleOrDefault(model => model.Provider == AssistantProvider.Anthropic
            && model.ProviderModelId == providerModelId)?.Id;
    }
}
