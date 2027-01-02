using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;

/// <summary>El tope en dólares de una corrida. Antes de cada llamada reserva lo peor que puede costar; sin lugar, la corta.</summary>
internal sealed class QualificationBudget(decimal capUsd)
{
    // Solo entra en la cuenta del sobre del pedido.
    private static readonly AssistantChatBinding Envelope = new(AssistantMode.PlatformKey, Guid.Empty, "qualification", AssistantEffort.High);
    private readonly Lock _gate = new();
    private decimal _reserved;
    private decimal _inputPrice;
    private decimal _outputPrice;

    internal decimal SpentUsd { get; private set; }
    /// <summary>Lo más que se reservó para una sola llamada: lo que hay que dejar libre para que la última entre.</summary>
    internal decimal LargestReserveUsd { get; private set; }
    internal int Calls { get; private set; }
    internal bool Exhausted { get; private set; }

    /// <summary>Los precios por millón de tokens del modelo que se califica.</summary>
    internal void SetPrices(decimal input, decimal output)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(input);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(output);
        (_inputPrice, _outputPrice) = (input, output);
    }

    /// <summary>
    /// Reserva la cota de producción, no una estimación: un token por byte de todo lo que viaja, con el razonamiento reenviado y su
    /// firma, y la salida entera. Lo que no se puede acotar no sale.
    /// </summary>
    internal decimal Reserve(IReadOnlyList<ChatMessage> messages, ChatOptions? options)
    {
        var bound = options is { Instructions: not null } or { ResponseFormat: not null } ? null
            : AssistantTurnContextGuard.Tokens(messages, [.. options?.Tools ?? []], Envelope);
        var input = bound <= AssistantTechnicalLimits.MaxInputTokens ? bound : null;
        var worst = Cost(input ?? 0, options?.MaxOutputTokens ?? AssistantTechnicalLimits.AuthoringMaxOutputTokens);
        lock (_gate)
        {
            if (_inputPrice == 0) throw new InvalidOperationException("The model prices are required before any call.");
            if (input is null || Exhausted || SpentUsd + _reserved + worst > capUsd)
            {
                Exhausted = true;
                throw new QualificationBudgetException();
            }
            _reserved += worst;
            LargestReserveUsd = Math.Max(LargestReserveUsd, worst);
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
            // Si alguna vez costó más que su cota, la cuenta ya no cuida el tope.
            Exhausted |= cost > reserved;
        }
    }

    private decimal Cost(long input, long output) => ((input * _inputPrice) + (output * _outputPrice)) / 1_000_000m;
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
            var finished = false;
            try
            {
                await foreach (var update in base.GetStreamingResponseAsync(sent, options, cancellationToken))
                {
                    foreach (var content in update.Contents.OfType<UsageContent>())
                        (usage ??= new UsageDetails()).Add(content.Details);
                    yield return update;
                }
                finished = true;
            }
            // Cortada a la mitad, lo informado al empezar no dice lo que contestó: se cobra la reserva.
            finally { budget.Settle(reserved, finished ? usage : null); }
        }
    }
}
