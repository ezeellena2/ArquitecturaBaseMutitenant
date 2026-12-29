using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;

/// <summary>Sólo reemplaza IChatClient: API, actor, tools, transacciones y PostgreSQL siguen siendo reales.</summary>
internal sealed class AssistantTurnTestProvider
{
    internal const string Prefix = "Primer fragmento ágil. ";
    internal const string Suffix = "Respuesta terminada.";
    internal const string Answer = Prefix + Suffix;
    internal const int InputTokens = 17;
    internal const int OutputTokens = 7;
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _calls;
    private int _titleCalls;
    internal int Calls => Volatile.Read(ref _calls);
    internal int TitleCalls => Volatile.Read(ref _titleCalls);
    internal bool IsReleased => _release.Task.IsCompleted;
    internal ConcurrentQueue<Invocation> Invocations { get; } = new();
    internal string? ToolKey { get; set; }
    /// <summary>Los argumentos de cada llamada a <see cref="ToolKey"/>; sin ninguno, por defecto.</summary>
    internal Dictionary<string, object?> ToolArguments { get; set; } = [];
    /// <summary>La herramienta de la llamada número N, si no son todas la misma.</summary>
    internal Func<int, string>? ToolKeyAt { get; set; }
    /// <summary>Los argumentos de la llamada número N, si cada una pide algo distinto.</summary>
    internal Func<int, Dictionary<string, object?>>? ToolArgumentsAt { get; set; }
    internal int ToolCycles { get; set; } = 1;
    internal int ToolCallsPerRound { get; set; } = 1;
    internal int ToolCallIdSize { get; set; }
    internal ConcurrentQueue<string> ToolResults { get; } = new();
    internal ConcurrentQueue<string> PreloadedScreenContexts { get; } = new();
    internal ConcurrentQueue<string[]> OfferedTools { get; } = new();
    internal ConcurrentQueue<string> Contexts { get; } = new();
    /// <summary>Cada pedido como le llega al proveedor, con lo que trae y las herramientas que ofrece.</summary>
    internal ConcurrentQueue<(IReadOnlyList<ChatMessage> Messages, IReadOnlyList<AITool> Tools)> Requests { get; } = new();
    /// <summary>Cada pedido tal como viajó, mensaje por mensaje: a diferencia de <see cref="Requests"/>, no cambia si después se toca uno.</summary>
    internal ConcurrentQueue<string[]> Sent { get; } = new();
    internal bool FailAfterPartial { get; set; }
    internal string? ReplyText { get; set; }
    internal bool OmitUsage { get; set; }
    internal const string SensitiveProviderError = "isolated-sensitive-provider-payload";
    internal AssistantTurnTestLogCapture Logs { get; } = new();
    internal HttpMessageHandler? Transport { get; set; }
    internal DbCommandInterceptor? DatabaseObserver { get; set; }

    /// <summary>Los momentos de una respuesta con texto en los que una prueba puede cambiar algo; el proveedor la espera.</summary>
    internal enum Moment { BeforeText, BetweenTexts, Title, BeforeTools, BeforeNextTools }
    internal Func<Moment, Task>? Reached { get; set; }
    private Task ReachAsync(Moment moment) => Reached?.Invoke(moment) ?? Task.CompletedTask;

    internal void Release() => _release.TrySetResult();
    internal IChatClientFactory Factory(IServiceProvider services) => new Clients(this, services);

    internal sealed record Invocation(Guid? Owner, Access? Access, Guid? TenantId, bool HasHttpRequest, bool HasTransaction);

    private void Record(IServiceProvider services, bool title)
    {
        var user = services.GetRequiredService<ICurrentUser>();
        var tenant = services.GetRequiredService<ITenantContext>();
        Invocations.Enqueue(new(user.UserId, user.Access, tenant.TenantId,
            services.GetRequiredService<IHttpContextAccessor>().HttpContext is not null,
            services.GetRequiredService<ApplicationDbContext>().Database.CurrentTransaction is not null));
        if (title) Interlocked.Increment(ref _titleCalls);
        else Interlocked.Increment(ref _calls);
    }

    private sealed class Clients(AssistantTurnTestProvider probe, IServiceProvider services) : IChatClientFactory
    {
        public Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Null(services.GetRequiredService<ApplicationDbContext>().Database.CurrentTransaction);
            if (probe.Transport is { } handler)
            {
                var binding = services.GetRequiredService<IAssistantChatContext>().Binding;
                Assert.NotNull(binding);
                var transport = new HttpClient(new AssistantProviderConnectHandler { InnerHandler = handler });
                return Task.FromResult(Result.Success<IChatClient>(new Client(probe, services, AnthropicChatClientBuilder.Build("isolated-roundtrip-key",
                    binding.ProviderModelId, binding.Effort, 2048, transport, clock: services.GetService<TimeProvider>()))));
            }
            return Task.FromResult(Result.Success<IChatClient>(new Client(probe, services)));
        }

        public Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class Client(AssistantTurnTestProvider probe, IServiceProvider services, IChatClient? transport = null) : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            probe.Record(services, title: true);
            await probe.ReachAsync(Moment.Title);
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, "Título de prueba"))
            {
                Usage = new UsageDetails { InputTokenCount = 1, OutputTokenCount = 1, TotalTokenCount = 2 },
            };
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (transport is not null)
            {
                await foreach (var update in transport.GetStreamingResponseAsync(messages, options, cancellationToken)) yield return update;
                yield break;
            }
            probe.Record(services, title: false);
            probe.OfferedTools.Enqueue(options?.Tools?.Select(tool => tool.Name).ToArray() ?? []);
            probe.Contexts.Enqueue(string.Join("\n", messages.Select(message => message.Text)));
            probe.Requests.Enqueue(([.. messages], [.. options?.Tools ?? []]));
            probe.Sent.Enqueue([.. messages.Select(message => JsonSerializer.Serialize(message, AIJsonUtilities.DefaultOptions))]);
            foreach (var preloaded in messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>()
                .Where(result => result.CallId == Application.Modules.Assistant.Services.AssistantScreenContextResolver.PreloadCallId))
            {
                probe.PreloadedScreenContexts.Enqueue(preloaded.Result is string text ? text : JsonSerializer.Serialize(preloaded.Result));
            }
            if (probe.ToolKey is { } toolKey)
            {
                // Las listas precargadas (acciones y datasets) son resultados que el turno arma solo, no respuestas a sus llamadas.
                var results = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>()
                    .Where(result => !result.CallId.EndsWith("-preload", StringComparison.Ordinal)).ToArray();
                if (results.Length < probe.ToolCycles * probe.ToolCallsPerRound)
                {
                    await probe.ReachAsync(results.Length == 0 ? Moment.BeforeTools : Moment.BeforeNextTools);
                    var calls = Enumerable.Range(0, probe.ToolCallsPerRound).Select(index =>
                    {
                        var number = results.Length + index + 1;
                        var ordinal = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var callId = probe.ToolCallIdSize == 0
                            ? (probe.ToolCallsPerRound == 1 ? "isolated-turn-tool" : "isolated-turn-tool-" + ordinal)
                            : new string('x', probe.ToolCallIdSize) + "-" + ordinal;
                        return (AIContent)new FunctionCallContent(callId, probe.ToolKeyAt?.Invoke(number) ?? toolKey,
                            new Dictionary<string, object?>(probe.ToolArgumentsAt?.Invoke(number) ?? probe.ToolArguments));
                    }).ToList();
                    yield return new ChatResponseUpdate
                    {
                        Role = ChatRole.Assistant,
                        Contents = calls,
                    };
                    yield return new ChatResponseUpdate
                    {
                        Contents = [new UsageContent(new UsageDetails { InputTokenCount = 3, OutputTokenCount = 2, TotalTokenCount = 5 })],
                        FinishReason = ChatFinishReason.ToolCalls,
                    };
                    yield break;
                }
                foreach (var result in results)
                    probe.ToolResults.Enqueue(result.Result is string text ? text : JsonSerializer.Serialize(result.Result));
            }
            if (probe.ReplyText is { } customReply)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, customReply);
                await probe._release.Task.WaitAsync(cancellationToken);
                if (probe.FailAfterPartial) throw new HttpRequestException(SensitiveProviderError);
            }
            else
            {
                await probe.ReachAsync(Moment.BeforeText);
                yield return new ChatResponseUpdate(ChatRole.Assistant, Prefix);
                // La primera lectura debe verse antes de liberar al proveedor; no medimos milisegundos.
                await probe._release.Task.WaitAsync(cancellationToken);
                await probe.ReachAsync(Moment.BetweenTexts);
                if (probe.FailAfterPartial) throw new HttpRequestException(SensitiveProviderError);
                yield return new ChatResponseUpdate(ChatRole.Assistant, Suffix);
            }
            if (probe.OmitUsage)
            {
                yield return new ChatResponseUpdate { FinishReason = ChatFinishReason.Stop };
                yield break;
            }
            yield return new ChatResponseUpdate
            {
                Contents = [new UsageContent(new UsageDetails
                {
                    InputTokenCount = InputTokens, OutputTokenCount = OutputTokens,
                    TotalTokenCount = InputTokens + OutputTokens,
                })],
                FinishReason = ChatFinishReason.Stop,
            };
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceType == typeof(IChatClient) && serviceKey is null ? this : null;

        public void Dispose() => transport?.Dispose();
    }
}
