using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

public sealed record AssistantChannelProviderResponse(string? Text, AssistantCallUsage? Usage, string? FailureCode)
{
    public override string ToString() => nameof(AssistantChannelProviderResponse);
}

public interface IAssistantChannelProvider
{
    bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages);
    Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct);
    Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct);
}
