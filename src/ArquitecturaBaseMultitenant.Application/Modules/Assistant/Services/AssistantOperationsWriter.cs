using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Guarda la política de funcionamiento y la clave de transcripción del Asistente dentro de la transacción del servicio.</summary>
internal sealed class AssistantOperationsWriter(IAssistantSettingsRepository repository, IAssistantModelReader models,
    IAssistantSpeechKeyProtector protector, AssistantSettingsAuditWriter audit, IAssistantOperationsReader reader,
    IOptions<AssistantSpeechOptions> speech)
{
    internal async Task<Result<AssistantPlatformSettings>> UpdateAsync(UpdateAssistantOperationsRequest request, CancellationToken token)
    {
        var row = await repository.GetPlatformAsync(request.Version!.Value, token);
        if (!AllowsModels(await models.ListAllAsync(token), request)) return AssistantErrors.ModelNotAllowed;

        var created = row is null;
        row ??= AssistantPlatformSettings.CreateDefaults(CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value);
        // Con la fila tomada, lo vigente antes del cambio: lo guardado o, la primera vez, lo de arranque.
        var previous = await reader.ReadAsync(token);
        var reason = AuditReason(request, row.EncryptedSpeechApiKey);
        var policy = ToPolicy(request);
        row.UpdateOperations(policy);
        if (request.SpeechKeyAction == AssistantKeyAction.Replace)
        {
            var key = request.SpeechApiKey!;
            row.ReplaceSpeechKey(protector.ProtectSpeech(key), key[^Math.Min(4, key.Length)..]);
        }
        else if (request.SpeechKeyAction == AssistantKeyAction.Clear) row.ReplaceSpeechKey(null, null);
        if (created) repository.Add(row); else repository.MarkUpdated(row);
        audit.RecordGlobal(reason, DescribeChanges(previous, policy, request.SpeechKeyAction != AssistantKeyAction.Keep));
        return row;
    }

    private string AuditReason(UpdateAssistantOperationsRequest request, byte[]? previousKey)
    {
        const string fallback = "Assistant operations updated";
        var reason = request.Reason!;
        bool ContainsKey(string? key) => !string.IsNullOrWhiteSpace(key) && reason.Contains(key, StringComparison.Ordinal);

        if (ContainsKey(request.SpeechApiKey) || ContainsKey(speech.Value.ApiKey)) return fallback;
        if (previousKey is null) return reason;
        // Si esta copia no abre la clave anterior, permitimos recuperarla sin guardar texto libre.
        string current;
        try { current = protector.UnprotectSpeech(previousKey); }
        catch (CryptographicException) { return fallback; }
        return ContainsKey(current) ? fallback : reason;
    }

    private static bool AllowsModels(IReadOnlyList<AssistantModelPriceResponse> catalog, UpdateAssistantOperationsRequest request)
    {
        foreach (var id in new[] { request.AuthoringModelId, request.ChannelModelId, request.DocumentModelId }.Where(id => id.HasValue))
        {
            var model = catalog.SingleOrDefault(model => model.Id == id);
            if (model is null || !AssistantModelCompatibilityPolicy.IsCompatible(model)) return false;
            if (id == request.AuthoringModelId && model.Technical!.MaxOutputTokens < AssistantTechnicalLimits.AuthoringMaxOutputTokens) return false;
        }
        return catalog.Any(model => model.IsActive && model.Provider == AssistantProvider.OpenAI
            && model.ProviderModelId == request.SpeechModel && model.Technical is { SupportsText: false });
    }

    private static AssistantOperationPolicy ToPolicy(UpdateAssistantOperationsRequest request) => new()
    {
        AuthoringModelId = request.AuthoringModelId,
        ChannelModelId = request.ChannelModelId,
        DocumentModelId = request.DocumentModelId,
        SpeechModel = request.SpeechModel!,
        TurnTimeoutSeconds = request.TurnTimeoutSeconds,
        ProviderTimeoutSeconds = request.ProviderTimeoutSeconds,
        UploadConcurrencyLimit = request.UploadConcurrencyLimit,
        UploadQueueLimit = request.UploadQueueLimit,
        UploadQueuePerOrganization = request.UploadQueuePerOrganization,
        UploadBodyTimeoutSeconds = request.UploadBodyTimeoutSeconds,
    };

    private static SecurityEventChanges DescribeChanges(AssistantOperationsResponse previous, AssistantOperationPolicy policy, bool keyChanged)
    {
        var changes = new SecurityEventChanges();
        changes.AddCount("assistant.turnTimeoutSeconds", previous.TurnTimeoutSeconds, policy.TurnTimeoutSeconds);
        changes.AddCount("assistant.providerTimeoutSeconds", previous.ProviderTimeoutSeconds, policy.ProviderTimeoutSeconds);
        changes.AddCount("assistant.uploadConcurrencyLimit", previous.UploadConcurrencyLimit, policy.UploadConcurrencyLimit);
        changes.AddCount("assistant.uploadQueueLimit", previous.UploadQueueLimit, policy.UploadQueueLimit);
        changes.AddCount("assistant.uploadQueuePerOrganization", previous.UploadQueuePerOrganization, policy.UploadQueuePerOrganization);
        changes.AddCount("assistant.uploadBodyTimeoutSeconds", previous.UploadBodyTimeoutSeconds, policy.UploadBodyTimeoutSeconds);
        changes.AddBoolean("assistant.operationModelsChanged", false, previous.AuthoringModelId != policy.AuthoringModelId
            || previous.ChannelModelId != policy.ChannelModelId || previous.DocumentModelId != policy.DocumentModelId || previous.SpeechModel != policy.SpeechModel);
        // El primer guardado prende las tareas que venían sin modelo de arranque: queda dicho aunque los modelos no cambien.
        changes.AddBoolean("assistant.operationsInForce", previous.HasStoredPolicy, true);
        changes.AddBoolean("assistant.speechKeyChanged", false, keyChanged);
        return changes;
    }
}
