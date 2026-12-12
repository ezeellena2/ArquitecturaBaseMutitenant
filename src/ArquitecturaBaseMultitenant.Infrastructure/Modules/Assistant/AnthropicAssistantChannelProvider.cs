using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

internal sealed class AnthropicAssistantChannelProvider(IAssistantSettingsReader settings, AssistantKeyProtector protector,
    AnthropicChatClientBuilder builder, IOptions<AssistantOptions> options) : IAssistantChannelProvider
{
    private static readonly AssistantCallUsage NothingSent = new(0, 0, 0, 0, 0, 0, 0, true);

    public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages) =>
        AssistantTurnContextGuard.Fits(messages, [], binding);

    public async Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct)
    {
        try
        {
            var own = binding.Mode == AssistantMode.OwnKey;
            var material = own ? await settings.FindOrganizationKeyAsync(ct) : await settings.FindPlatformKeyAsync(ct);
            var key = material.Ciphertext is not null
                ? protector.UnprotectForChannel(material.Ciphertext, binding.Mode)
                : !own && !material.HasOverride ? options.Value.Platform.ApiKey : null;
            return string.IsNullOrWhiteSpace(key) ? AssistantErrors.SettingsNotConfigured
                : Result.Success(builder.Build(key, binding.ProviderModelId, binding.Effort, AssistantTechnicalLimits.MaxOutputTokens));
        }
        catch (CryptographicException) { return AssistantErrors.ProviderKeyUnreadable; }
    }

    public async Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        try
        {
            var response = await client.GetResponseAsync(messages, cancellationToken: ct);
            var usage = response.Usage is { } counts
                ? new AssistantCallUsage(counts.InputTokenCount, counts.OutputTokenCount, counts.CachedInputTokenCount ?? 0,
                    null, null, null, counts.ReasoningTokenCount, false)
                : null;
            return new(response.Text, usage, null);
        }
        catch (HttpRequestException error)
        {
            var code = AssistantProviderFailureClassifier.Classify(error);
            return new(null, code == AssistantErrors.ProviderUnavailableCode ? NothingSent : null, code);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(null, null, AssistantErrors.ProviderUncertainCode);
        }
    }
}
