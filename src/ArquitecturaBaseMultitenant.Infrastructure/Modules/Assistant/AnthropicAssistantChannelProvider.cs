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
    AnthropicChatClientBuilder builder, IOptions<AssistantOptions> options) : IAssistantChannelProvider, IAssistantChannelAuthoringProvider
{
    private static readonly AssistantCallUsage NothingSent = new(0, 0, 0, 0, 0, 0, 0, true);

    public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages) =>
        AssistantTurnContextGuard.Fits(messages, [], binding);

    public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages, IReadOnlyList<AITool> tools) =>
        AssistantTurnContextGuard.Fits(messages, tools, binding);

    public Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct) =>
        OpenAsync(binding, AssistantTechnicalLimits.MaxOutputTokens, ct);

    public Task<Result<IChatClient>> OpenAuthoringAsync(AssistantChatBinding binding, CancellationToken ct) =>
        OpenAsync(binding, AssistantTechnicalLimits.AuthoringMaxOutputTokens, ct);

    private async Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, int maxOutputTokens, CancellationToken ct)
    {
        try
        {
            var own = binding.Mode == AssistantMode.OwnKey;
            var material = own ? await settings.FindOrganizationKeyAsync(ct) : await settings.FindPlatformKeyAsync(ct);
            var key = material.Ciphertext is not null
                ? protector.UnprotectForChannel(material.Ciphertext, binding.Mode)
                : !own && !material.HasOverride ? options.Value.Platform.ApiKey : null;
            return string.IsNullOrWhiteSpace(key) ? AssistantErrors.SettingsNotConfigured
                : Result.Success(await builder.BuildForCurrentPolicyAsync(key, binding.ProviderModelId, binding.Effort, maxOutputTokens, ct));
        }
        catch (CryptographicException) { return AssistantErrors.ProviderKeyUnreadable; }
    }

    public async Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        var response = await InvokeCoreAsync(client, messages, null, ct);
        return new(response.Text, response.Usage, response.FailureCode);
    }

    public Task<AssistantChannelAuthoringProviderResponse> InvokeAuthoringAsync(IChatClient client, IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<AITool> tools, CancellationToken ct) =>
        InvokeCoreAsync(client, messages, new ChatOptions { Tools = [.. tools], MaxOutputTokens = AssistantTechnicalLimits.AuthoringMaxOutputTokens }, ct);

    private static async Task<AssistantChannelAuthoringProviderResponse> InvokeCoreAsync(IChatClient client, IReadOnlyList<ChatMessage> messages,
        ChatOptions? options, CancellationToken ct)
    {
        try
        {
            var response = await client.GetResponseAsync(messages, options, ct);
            var usage = response.Usage is { } counts
                ? new AssistantCallUsage(counts.InputTokenCount, counts.OutputTokenCount, counts.CachedInputTokenCount ?? 0,
                    null, null, null, counts.ReasoningTokenCount, false)
                : null;
            return new([.. response.Messages], response.Text, usage, null);
        }
        catch (HttpRequestException error)
        {
            var code = AssistantProviderFailureClassifier.Classify(error);
            return new([], null, code == AssistantErrors.ProviderUnavailableCode ? NothingSent : null, code);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new([], null, null, AssistantErrors.ProviderUncertainCode);
        }
    }
}
