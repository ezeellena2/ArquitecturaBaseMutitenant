using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantSpeechModelPolicy(IFileStorageStatus storage, IAssistantModelReader models,
    IAssistantSpeechClient speech, IOptions<AssistantSpeechOptions> options, IAssistantOperationsReader? operations = null)
{
    internal async Task<AssistantModelPriceResponse?> ReadAsync(CancellationToken ct)
    {
        var settings = operations is null ? null : await operations.ReadAsync(ct);
        if (!storage.IsConfigured || !(settings?.HasSpeechKey ?? !string.IsNullOrWhiteSpace(options.Value.ApiKey))
            || !(speech.CanTranscribe(FileMediaTypes.AudioWebm) || speech.CanTranscribe(FileMediaTypes.AudioMp4))) return null;
        return (await models.ListAllAsync(ct)).SingleOrDefault(model => model.Provider == AssistantProvider.OpenAI
            && model.IsActive && model.ProviderModelId == (settings?.SpeechModel ?? options.Value.Model) && model.Technical is not null);
    }

    internal async Task<bool> CanUseAsync(string admittedProviderModelId, string mediaType, CancellationToken ct)
    {
        var settings = operations is null ? null : await operations.ReadAsync(ct);
        return storage.IsConfigured && (settings?.HasSpeechKey ?? !string.IsNullOrWhiteSpace(options.Value.ApiKey))
            && string.Equals(admittedProviderModelId, settings?.SpeechModel ?? options.Value.Model, StringComparison.Ordinal)
            && speech.CanTranscribe(mediaType);
    }

    internal async Task<AssistantAudioRecordingResponse?> DescribeRecordingAsync(CancellationToken ct)
    {
        if (await ReadAsync(ct) is null) return null;
        string[] formats = [FileMediaTypes.AudioWebm, FileMediaTypes.AudioMp4];
        var supported = formats.Where(speech.CanTranscribe).ToArray();
        return supported.Length == 0 ? null : new(supported, AssistantTechnicalLimits.MaxAudioBytes);
    }
}
