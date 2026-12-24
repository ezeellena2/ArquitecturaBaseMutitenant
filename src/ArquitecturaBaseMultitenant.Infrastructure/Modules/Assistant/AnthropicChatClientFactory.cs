using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

internal sealed class AnthropicChatClientFactory(IAssistantConfigurationPolicy policy, IAssistantSettingsReader settings,
    IAssistantKeyProtector protector, IOptions<AssistantOptions> options, ICurrentUser user, IAssistantModelReader models,
    IAssistantChatContext execution, AnthropicChatClientBuilder clients) : IChatClientFactory
{
    public async Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken)
    {
        var binding = execution.Binding;
        var authoring = binding?.OffersAuthoring == true;
        var resolved = authoring ? await policy.ResolveAuthoringAsync(cancellationToken) : await policy.ResolveAsync(cancellationToken);
        if (resolved.IsFailure) return resolved.Error;
        var configuration = resolved.Value;
        if (binding is not null)
        {
            if (configuration.Mode != binding.Mode) return AssistantErrors.SettingsNotConfigured;
            if (authoring && configuration.Model.Id != binding.ModelId) return AssistantErrors.ModelNotAllowed;
            var admittedModel = (await models.ListAllAsync(cancellationToken)).SingleOrDefault(model => model.Id == binding.ModelId);
            if (admittedModel is null || admittedModel.ProviderModelId != binding.ProviderModelId ||
                !AssistantModelCompatibilityPolicy.Supports(admittedModel, binding.Effort)) return AssistantErrors.ModelNotAllowed;
            if (binding.Mode == AssistantMode.PlatformKey && !await clients.IsAllowedBindingAsync(binding.ModelId, authoring,
                (await settings.FindPlatformAsync(cancellationToken)).AllowedModelIds, cancellationToken))
                return AssistantErrors.ModelNotAllowed;
            configuration = configuration with { Model = admittedModel, Effort = binding.Effort };
        }
        try
        {
            var material = configuration.Mode == AssistantMode.OwnKey
                ? await settings.FindOrganizationKeyAsync(cancellationToken) : await settings.FindPlatformKeyAsync(cancellationToken);
            var key = material.Ciphertext is not null
                ? configuration.Mode == AssistantMode.OwnKey ? protector.UnprotectOrganization(material.Ciphertext) : protector.UnprotectPlatform(material.Ciphertext)
                : configuration.Mode == AssistantMode.PlatformKey && !material.HasOverride ? options.Value.Platform.ApiKey : null;
            if (string.IsNullOrWhiteSpace(key)) return AssistantErrors.SettingsNotConfigured;
            var outputCap = authoring ? AssistantTechnicalLimits.AuthoringMaxOutputTokens : AssistantTechnicalLimits.MaxOutputTokens;
            return Result.Success(await clients.BuildForCurrentPolicyAsync(key, configuration.Model.ProviderModelId, configuration.Effort, outputCap, cancellationToken));
        }
        // 0064 §7: la clave que dejó de abrirse después de admitir el turno falla sin llamar al proveedor; el cupo vuelve.
        catch (CryptographicException) { return AssistantErrors.ProviderKeyUnreadable; }
    }
    public async Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken)
    {
        if (user.UserId is null || user.Access is not (Domain.Users.Access.Business or Domain.Users.Access.Platform))
            throw new InvalidOperationException("Key validation requires an authorized configuration identity.");
        var model = (await models.ListAllAsync(cancellationToken))
            .SingleOrDefault(value => value.Id == modelId && AssistantModelCompatibilityPolicy.IsCompatible(value));
        if (model is null) return AssistantErrors.ModelNotAllowed;
        var effort = model.Technical!.Efforts.Contains(AssistantEffort.Low)
            ? AssistantEffort.Low
            : model.Technical.Efforts.Contains(AssistantEffort.Medium)
                ? AssistantEffort.Medium
                : model.Technical.Efforts[0];
        return await clients.ValidateDraftAsync(key, model.ProviderModelId, cancellationToken, effort);
    }
}
