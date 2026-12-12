using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;

/// <summary>Autoresponde a escenarios sintéticos sobre los trabajos reales de canal, únicamente en el host Testing.</summary>
internal sealed class RecorridoChannelProvider : IAssistantChannelProvider
{
    internal const string ModelId = "claude-haiku-5-5";
    private static readonly AssistantCallUsage Usage = new(10, 2, 0, 0, 0, 0, 0, true);

    public RecorridoChannelProvider(IHostEnvironment environment)
    {
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("The channel fixture requires Testing.");
    }

    public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages) => true;

    public Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Success<IChatClient>(new StubClient()));
    }

    public Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var formatted = messages.Single(message => message.Role == ChatRole.System).Text?.Contains("propose_rule", StringComparison.Ordinal) == true
            ? """{"rule":{"event":"Received","conditions":[],"actions":[{"kind":"BuildPdf"}]}}"""
            : ReplyTo(messages.Single(message => message.Role == ChatRole.User).Text
                ?? throw new InvalidOperationException("The channel fixture did not receive a turn."));
        return Task.FromResult(new AssistantChannelProviderResponse(formatted, Usage, null));
    }

    internal static string ReplyTo(string prompt)
    {
        var end = prompt.IndexOf('\n');
        using var json = JsonDocument.Parse(end >= 0 ? prompt[..end] : prompt);
        var turn = json.RootElement;
        var last = turn.GetProperty("messages").EnumerateArray().Last(item => item.GetProperty("isIncoming").GetBoolean())
            .GetProperty("text").GetString() ?? string.Empty;
        if (last.Contains("E23:servicio", StringComparison.Ordinal))
        {
            var target = turn.GetProperty("candidates").EnumerateArray()
                .FirstOrDefault(item => item.GetProperty("name").GetString() == "Pedido de service E23");
            if (target.ValueKind == JsonValueKind.Object)
                return JsonSerializer.Serialize(new { actions = new[] { new { kind = "OfferForm", definitionId = target.GetProperty("definitionId").GetGuid() } } });
        }
        if (last.Contains("E23:desconocido", StringComparison.Ordinal))
            return """{"actions":[{"kind":"Handoff","why":"No tenemos confirmado ese dato."}]}""";
        if (last.Contains("E23:rafaga", StringComparison.Ordinal))
            return """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Sí, hacemos envíos a Córdoba."},{"kind":"AnswerFromKnowledge","reply":"Podés consultar por tu pedido."},{"kind":"AnswerFromKnowledge","reply":"Gracias por escribir a Grupo Delta."}]}""";
        return """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Sí, hacemos envíos a Córdoba."}]}""";
    }

    private sealed class StubClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
