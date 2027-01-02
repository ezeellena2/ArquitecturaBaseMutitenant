using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;

/// <summary>
/// El modelo simulado: propone lo que dice el guion del caso y contesta. Sirve para probar el recorrido, las reglas y el tope; no dice
/// nada de cómo se va a portar un modelo real.
/// </summary>
internal sealed class SimulatedQualificationModel : IChatClientFactory, IChatClient
{
    private const string CallId = "qualification-proposal";
    internal QualificationCase? Current { get; set; }
    /// <summary>Cambia lo que propone en un caso, para simular un modelo que se equivoca.</summary>
    internal Func<QualificationCase, IReadOnlyDictionary<string, object?>?>? Mistake { get; init; }
    internal Func<QualificationCase, bool>? Fails { get; init; }

    public Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success<IChatClient>(this));

    public Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Calificación")) { Usage = Usage(200, 10) });

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        var item = Current ?? throw new InvalidOperationException("The simulated model needs its case.");
        if (Fails?.Invoke(item) == true) throw new HttpRequestException("Simulated provider failure.");
        var script = Mistake is null ? item.Script : Mistake(item);
        var answered = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Any(result => result.CallId == CallId);
        // Un modelo real podría buscar las acciones en el catálogo. Este no: si el turno no las ofrece de entrada, el caso lo muestra.
        if (script is not null && !answered
            && options?.Tools?.SingleOrDefault(row => row.Name == AssistantActionTools.ProposeKey) is { } tool)
        {
            yield return new() { Role = ChatRole.Assistant, Contents = [new FunctionCallContent(CallId, tool.Name, new Dictionary<string, object?>(script))] };
            yield return new() { Contents = [new UsageContent(Usage(8500, 200))], FinishReason = ChatFinishReason.ToolCalls };
            yield break;
        }
        yield return new(ChatRole.Assistant, "Listo.");
        yield return new() { Contents = [new UsageContent(Usage(8800, 100))], FinishReason = ChatFinishReason.Stop };
    }

    private static UsageDetails Usage(int input, int output) =>
        new() { InputTokenCount = input, OutputTokenCount = output, TotalTokenCount = input + output };

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType == typeof(IChatClient) && serviceKey is null ? this : null;

    public void Dispose() { }
}
