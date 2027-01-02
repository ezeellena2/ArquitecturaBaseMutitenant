using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;

/// <summary>El tope en dólares de una corrida. Antes de cada llamada reserva lo peor que puede costar; sin lugar, la corta.</summary>
internal sealed class QualificationBudget(decimal capUsd)
{
    private const int DefaultOutputTokens = 4096;
    // Más tokens por carácter de los que mide el proveedor en español: la reserva tiene que pecar de alta.
    private const decimal CharactersPerToken = 2.5m;
    private readonly Lock _gate = new();
    private decimal _reserved;
    private decimal _inputPrice;
    private decimal _outputPrice;

    internal decimal SpentUsd { get; private set; }
    internal int Calls { get; private set; }
    internal bool Exhausted { get; private set; }

    /// <summary>Los precios por millón de tokens del modelo que se califica.</summary>
    internal void SetPrices(decimal input, decimal output)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(input);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(output);
        (_inputPrice, _outputPrice) = (input, output);
    }

    internal decimal Reserve(IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var characters = messages.SelectMany(message => message.Contents).Sum(Length)
            + (options?.Tools?.OfType<AIFunctionDeclaration>().Sum(tool => tool.Name.Length + tool.Description.Length + tool.JsonSchema.GetRawText().Length) ?? 0);
        var worst = Cost((long)Math.Ceiling(characters / CharactersPerToken), options?.MaxOutputTokens ?? DefaultOutputTokens);
        lock (_gate)
        {
            if (_inputPrice == 0) throw new InvalidOperationException("The model prices are required before any call.");
            if (Exhausted || SpentUsd + _reserved + worst > capUsd)
            {
                Exhausted = true;
                throw new QualificationBudgetException();
            }
            _reserved += worst;
            Calls++;
        }
        return worst;
    }

    /// <summary>Sin consumo informado se cobra la reserva entera: lo que no se sabe no es gratis.</summary>
    internal void Settle(decimal reserved, UsageDetails? usage)
    {
        var cost = usage is { InputTokenCount: { } input, OutputTokenCount: { } output } ? Cost(input, output) : reserved;
        lock (_gate)
        {
            _reserved -= reserved;
            SpentUsd += cost;
        }
    }

    private decimal Cost(long input, long output) => ((input * _inputPrice) + (output * _outputPrice)) / 1_000_000m;

    private static int Length(AIContent content) => content switch
    {
        TextContent text => text.Text.Length,
        FunctionCallContent call => call.Name.Length + JsonSerializer.Serialize(call.Arguments).Length,
        FunctionResultContent { Result: string result } => result.Length,
        FunctionResultContent result => JsonSerializer.Serialize(result.Result).Length,
        _ => 0,
    };
}

/// <summary>La corrida llegó a su tope: no se hace ninguna llamada más.</summary>
internal sealed class QualificationBudgetException() : Exception("The qualification budget is exhausted.");

/// <summary>Mide y limita las llamadas del cliente de verdad, sin cambiar qué le llega ni qué contesta.</summary>
internal sealed class BudgetedChatClientFactory(IChatClientFactory inner, QualificationBudget budget) : IChatClientFactory
{
    public async Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken)
    {
        var created = await inner.CreateAsync(cancellationToken);
        return created.IsFailure ? created.Error : Result.Success<IChatClient>(new Client(created.Value, budget));
    }

    public Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The qualification never validates keys.");

    private sealed class Client(IChatClient inner, QualificationBudget budget) : DelegatingChatClient(inner)
    {
        public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var sent = messages.ToArray();
            var reserved = budget.Reserve(sent, options);
            UsageDetails? usage = null;
            try
            {
                var response = await base.GetResponseAsync(sent, options, cancellationToken);
                usage = response.Usage;
                return response;
            }
            finally { budget.Settle(reserved, usage); }
        }

        public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var sent = messages.ToArray();
            var reserved = budget.Reserve(sent, options);
            UsageDetails? usage = null;
            try
            {
                await foreach (var update in base.GetStreamingResponseAsync(sent, options, cancellationToken))
                {
                    foreach (var content in update.Contents.OfType<UsageContent>())
                        (usage ??= new UsageDetails()).Add(content.Details);
                    yield return update;
                }
            }
            finally { budget.Settle(reserved, usage); }
        }
    }
}
