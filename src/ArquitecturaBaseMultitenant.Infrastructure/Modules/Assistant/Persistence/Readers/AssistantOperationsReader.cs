using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;

internal sealed class AssistantOperationsReader(ApplicationDbContext context, IAssistantSpeechKeyProtector protector,
    IOptions<AssistantSpeechOptions> speech, IOptions<AssistantOptions> legacy) : IAssistantOperationsReader
{
    private Task<Stored?>? _stored;
    public void Invalidate() => _stored = null;

    private Task<Stored?> LoadAsync(CancellationToken ct)
    {
        // Una lectura cancelada o fallida no queda como la de todo el pedido: el cierre de un turno vuelve a leer.
        if (_stored is { IsCompleted: true, IsCompletedSuccessfully: false }) _stored = null;
        return _stored ??= context.Set<AssistantPlatformSettings>().AsNoTracking()
            .Select(row => new Stored(row.Version, row.Operations, row.EncryptedSpeechApiKey, row.MaskedSpeechKeySuffix, row.HasSpeechKeyOverride))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<AssistantOperationsResponse> ReadAsync(CancellationToken ct)
    {
        var row = await LoadAsync(ct);
        var policy = row?.Operations ?? await ReadLegacyAsync(ct);
        var startupKey = speech.Value.ApiKey;
        var fallback = row?.HasSpeechKeyOverride != true && !string.IsNullOrWhiteSpace(startupKey);
        return new AssistantOperationsResponse
        {
            Version = row?.Version ?? 0,
            AuthoringModelId = policy.AuthoringModelId,
            ChannelModelId = policy.ChannelModelId,
            HasStoredPolicy = row?.Operations is not null,
            DocumentModelId = policy.DocumentModelId,
            SpeechModel = policy.SpeechModel,
            TurnTimeoutSeconds = policy.TurnTimeoutSeconds,
            ProviderTimeoutSeconds = policy.ProviderTimeoutSeconds,
            UploadConcurrencyLimit = policy.UploadConcurrencyLimit,
            UploadQueueLimit = policy.UploadQueueLimit,
            UploadQueuePerOrganization = policy.UploadQueuePerOrganization,
            UploadBodyTimeoutSeconds = policy.UploadBodyTimeoutSeconds,
            HasSpeechKey = row?.EncryptedSpeechApiKey is not null || fallback,
            MaskedSpeechKeySuffix = fallback ? startupKey![^Math.Min(4, startupKey!.Length)..] : row?.MaskedSpeechKeySuffix,
        };
    }

    private async Task<AssistantOperationPolicy> ReadLegacyAsync(CancellationToken ct)
    {
        var options = legacy.Value;
        string?[] ids = [options.Authoring.ProviderModelId, options.Channel.ProviderModelId, options.Documents.ProviderModelId];
        var existing = await context.Set<AssistantModelPrice>().AsNoTracking()
            .Where(model => model.Provider == nameof(AssistantProvider.Anthropic) && ids.Contains(model.ProviderModelId))
            .Select(model => new { model.Id, model.ProviderModelId }).ToListAsync(ct);
        return new AssistantOperationPolicy
        {
            AuthoringModelId = existing.SingleOrDefault(model => model.ProviderModelId == options.Authoring.ProviderModelId)?.Id,
            ChannelModelId = existing.SingleOrDefault(model => model.ProviderModelId == options.Channel.ProviderModelId)?.Id,
            DocumentModelId = existing.SingleOrDefault(model => model.ProviderModelId == options.Documents.ProviderModelId)?.Id,
            SpeechModel = speech.Value.Model,
            TurnTimeoutSeconds = (int)options.TurnTimeout.TotalSeconds,
            ProviderTimeoutSeconds = (int)options.ProviderTimeout.TotalSeconds,
            UploadConcurrencyLimit = options.Uploads.ConcurrencyLimit,
            UploadQueueLimit = options.Uploads.QueueLimit,
            UploadQueuePerOrganization = options.Uploads.QueuePerOrganization,
            UploadBodyTimeoutSeconds = (int)options.Uploads.BodyTimeout.TotalSeconds,
        };
    }

    public async Task<string?> ReadSpeechKeyAsync(CancellationToken ct)
    {
        var row = await LoadAsync(ct);
        return row?.EncryptedSpeechApiKey is { } cipher ? protector.UnprotectSpeech(cipher)
            : row?.HasSpeechKeyOverride == true ? null : speech.Value.ApiKey;
    }

    public async Task<bool> IsSpeechKeyUnreadableAsync(CancellationToken ct) =>
        (await LoadAsync(ct))?.EncryptedSpeechApiKey is { } cipher && !protector.CanUnprotectSpeech(cipher);

    private sealed record Stored(uint Version, AssistantOperationPolicy? Operations, byte[]? EncryptedSpeechApiKey,
        string? MaskedSpeechKeySuffix, bool HasSpeechKeyOverride)
    {
        public override string ToString() => "AssistantOperationsStored { [REDACTED] }";
    }
}
