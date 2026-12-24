using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed record AssistantAudioInput(Stream Content, string MediaType);

internal sealed class AssistantAudioInputResolver(IStoredFileReader files, IFileStore storage, AssistantChannelContextResolver membership,
    IPermissionService permissions, AssistantSpeechModelPolicy models)
{
    internal async Task<AssistantAudioInput?> OpenAsync(AssistantAudio row, CancellationToken ct)
    {
        if (await membership.ReadAsync(ct) is null || !await permissions.HasPermissionAsync(row.OwnerUserId, Permissions.Assistant.Use, ct)
            || await files.FindActiveAsync(AssistantAudio.FileUse, row.FileId, ct) is not { } file
            || !await models.CanUseAsync(row.ProviderModelId, file.MediaType, ct)) return null;
        var content = await storage.OpenReadAsync(file.StorageKey, ct);
        return content is null ? null : new AssistantAudioInput(content, file.MediaType);
    }
}
