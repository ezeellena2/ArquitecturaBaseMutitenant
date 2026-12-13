using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAuthoringModelPolicy(IOptions<AssistantOptions> options)
{
    public bool IsQualified(AssistantModelPriceResponse model, AssistantEffort effort) =>
        IsQualified(options.Value.Authoring.ProviderModelId, model, effort);

    internal bool IsQualifiedForChannel(AssistantModelPriceResponse model, AssistantEffort effort) =>
        string.Equals(options.Value.Channel.ProviderModelId, model.ProviderModelId, StringComparison.Ordinal)
        && IsQualified(options.Value.Channel.AuthoringQualifiedProviderModelId, model, effort);

    private static bool IsQualified(string? selected, AssistantModelPriceResponse model, AssistantEffort effort) =>
        selected is { Length: > 0 }
        && string.Equals(selected, model.ProviderModelId, StringComparison.Ordinal)
        && AssistantModelCompatibilityPolicy.Supports(model, effort)
        && model.Technical is { MaxOutputTokens: >= AssistantTechnicalLimits.AuthoringMaxOutputTokens };
}
