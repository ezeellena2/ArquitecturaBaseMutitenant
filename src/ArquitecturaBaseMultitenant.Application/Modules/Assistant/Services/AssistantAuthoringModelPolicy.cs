using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAuthoringModelPolicy(IOptions<AssistantOptions> options, IAssistantOperationsReader? operations = null)
{
    internal Task<AssistantOperationsResponse?> ReadOperationsAsync(CancellationToken ct) =>
        operations is null ? Task.FromResult<AssistantOperationsResponse?>(null) : ReadCurrentAsync(ct);

    private async Task<AssistantOperationsResponse?> ReadCurrentAsync(CancellationToken ct) => await operations!.ReadAsync(ct);

    internal bool IsQualifiedTask(AssistantModelPriceResponse model, AssistantEffort effort, AssistantOperationsResponse? policy,
        bool channel) => policy is not { HasStoredPolicy: true }
            ? channel ? IsQualifiedForChannel(model, effort) : IsQualified(model, effort)
            : AssistantModelCompatibilityPolicy.Supports(model, effort)
                && model.Technical is { MaxOutputTokens: >= AssistantTechnicalLimits.AuthoringMaxOutputTokens };

    internal static bool IsAllowedTask(Guid modelId, IReadOnlyList<Guid> allowed, AssistantOperationsResponse? policy,
        Guid? selected, bool task) => allowed.Contains(modelId) || task && policy?.HasStoredPolicy == true && selected == modelId;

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
