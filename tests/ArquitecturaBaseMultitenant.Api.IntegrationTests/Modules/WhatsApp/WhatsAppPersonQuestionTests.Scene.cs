using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.WhatsAppEmployeeJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>El montaje: la app instalada con PostgreSQL, sus permisos y sus colas. Solo son dobles el modelo y Meta.</summary>
public sealed partial class WhatsAppPersonQuestionTests
{
    /// <summary>La cola entrega por sus consumidores reales, en orden, cuando la prueba lo pide.</summary>
    internal sealed class Scene : IAsyncDisposable
    {
        internal required WhatsAppEmployeeJourney Journey { get; init; }
        internal required WebApplicationFactory<Program> Host { get; init; }
        internal AssistantTurnTestProvider Model { get; } = new();
        internal Classifier Intent { get; } = new();
        internal Cloud Meta { get; } = new();
        internal SignalQueue Queue => SignalQueue.Of(Host);

        internal static async Task<Scene> StartAsync(ApiFactory factory, Action<IWebHostBuilder>? configure = null)
        {
            var (model, intent, meta) = (new AssistantTurnTestProvider(), new Classifier(), new Cloud());
            model.Release();
            var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: Settings).WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Assistant:Platform:ApiKey", "isolated-turn-provider-key");
                builder.UseSetting("Assistant:TurnWorkerEnabled", "true");
                SignalQueue.Install(builder, TimeSpan.FromSeconds(1), typeof(AskWhatsAppPersonQuestion), typeof(DeliverWhatsAppPersonAnswer),
                    typeof(ResumeWhatsAppPersonQuestion), typeof(ExecuteAssistantTurn), typeof(SaveWhatsAppAssistantAction));
                configure?.Invoke(builder);
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IChatClientFactory>();
                    services.AddScoped<IChatClientFactory>(model.Factory);
                    services.RemoveAll<IAssistantChannelProvider>();
                    services.AddSingleton<IAssistantChannelProvider>(intent);
                    services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => meta);
                });
            });
            var journey = await WhatsAppEmployeeJourney.StartAsync(factory, host);
            host.Services.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId =
                await AssistantConversationAgentTests.ScheduledModelAsync(host.Services);
            return new(model, intent, meta) { Host = host, Journey = journey };
        }

        private Scene(AssistantTurnTestProvider model, Classifier intent, Cloud meta) => (Model, Intent, Meta) = (model, intent, meta);

        /// <summary>Escribe por WhatsApp y atiende la ráfaga, que es lo que hace el turno de la organización al vencer.</summary>
        internal async Task WriteAsync(Employee employee, params string[] burst)
        {
            await PassAsync(employee, TimeSpan.FromSeconds(30));
            foreach (var text in burst) await Journey.ReceiveAsync(employee, text);
            await BurstAsync(employee);
        }

        /// <summary>Pasa un rato en el chat: lo que ya tiene queda más atrás y lo próximo es otra ráfaga.</summary>
        internal Task PassAsync(Employee employee, TimeSpan time) => Journey.InTenantAsync(async db =>
        {
            if (await db.Set<WhatsAppChat>().AsNoTracking().SingleOrDefaultAsync(row => row.WaId == employee.Phone, Ct) is not { } chat) return;
            await db.Set<WhatsAppChatMessage>().Where(row => row.ChatId == chat.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.CreatedAtUtc, row => row.CreatedAtUtc - time), Ct);
            await db.Set<WhatsAppChat>().Where(row => row.Id == chat.Id).ExecuteUpdateAsync(set => set
                .SetProperty(row => row.LastMessageAtUtc, row => row.LastMessageAtUtc - time)
                .SetProperty(row => row.LastInboundAtUtc, row => row.LastInboundAtUtc - time)
                .SetProperty(row => row.WaitingSinceUtc, row => row.WaitingSinceUtc - time), Ct);
        });

        /// <summary>Entra algo que no es texto: un audio, con lo que dice, o una foto.</summary>
        internal Task AddMediaAsync(Employee employee, WhatsAppMediaKind kind, string? transcript = null) => Journey.InTenantAsync(async db =>
        {
            var chat = await db.Set<WhatsAppChat>().SingleAsync(row => row.WaId == employee.Phone, Ct);
            // Un poco antes de lo próximo: Meta informa la hora en segundos enteros.
            var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime.AddSeconds(-3);
            var message = WhatsAppChatMessage.Inbound(chat.Id, "wamid.media." + Guid.NewGuid().ToString("N"), null, kind, nowUtc);
            if (transcript is not null) Assert.True(message.RecordTranscription(transcript));
            db.Add(message);
            chat.RecordInbound(nowUtc, null);
        });

        /// <summary>Entra un audio que todavía no se pasó a texto.</summary>
        internal async Task<Guid> AddAudioAsync(Employee employee)
        {
            Guid id = default;
            await Journey.InTenantAsync(async db =>
            {
                var chat = await db.Set<WhatsAppChat>().SingleAsync(row => row.WaId == employee.Phone, Ct);
                var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime.AddSeconds(-20);
                var message = WhatsAppChatMessage.Inbound(chat.Id, "wamid.media." + Guid.NewGuid().ToString("N"), null, WhatsAppMediaKind.Audio, nowUtc);
                var link = WhatsAppChatFile.Inbound(message, "fake-media", "audio/ogg", null, null);
                link.Fail();
                db.AddRange(message, link);
                chat.RecordInbound(nowUtc, null);
                id = message.Id;
            });
            return id;
        }

        /// <summary>La transcripción termina: la escribe el mismo escritor que usa el turno de audios.</summary>
        internal async Task TranscribeAsync(Employee employee, Guid messageId, string transcript)
        {
            var chat = await ChatAsync(employee);
            await using var scope = Host.Services.CreateAsyncScope();
            using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(Journey.Tenant);
            var written = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(token =>
                scope.ServiceProvider.GetRequiredService<WhatsAppChatAudioWriter>().WriteAsync(new(Journey.Tenant, chat.Id, messageId), transcript, token),
                CommitPolicy.OnSuccess, Ct);
            Assert.True(written.IsSuccess);
        }

        internal async Task BurstAsync(Employee employee)
        {
            var chat = await ChatAsync(employee);
            if (chat is not { AssistantBurstMessageId: { } message, TurnDueAtUtc: { } dueAtUtc }) return;
            await SignalQueue.ConsumeAsync(Host, new RunWhatsAppAssistantTurn(Journey.Tenant, chat.Id, message, dueAtUtc,
                chat.AttentionMode == WhatsAppAttentionMode.Person), Ct);
        }

        internal async Task<WhatsAppChat> ChatAsync(Employee employee)
        {
            WhatsAppChat? chat = null;
            await Journey.InTenantAsync(async db => chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == employee.Phone, Ct));
            return chat!;
        }

        /// <summary>Corre la pregunta, el turno y la entrega, y después el envío a Meta.</summary>
        internal async Task AnswerAsync()
        {
            await Queue.DeliverAsync(Host, Ct);
            await SendAsync();
        }

        internal Task SendAsync() => WhatsAppFormSendTests.DrainOutboxAsync(Host.Services);

        internal IReadOnlyList<string> Received(Employee employee) => Meta.To(employee.Phone);

        internal async Task<IReadOnlyList<string>> ChatTextsAsync(Employee employee)
        {
            IReadOnlyList<string> texts = [];
            var chat = await ChatAsync(employee);
            await Journey.InTenantAsync(async db => texts = await db.Set<WhatsAppChatMessage>().AsNoTracking().Where(row => row.ChatId == chat.Id)
                .OrderBy(row => row.CreatedAtUtc).ThenBy(row => row.Id).Select(row => row.Text ?? string.Empty).ToListAsync(Ct));
            return texts;
        }

        internal async Task<IReadOnlyList<string>> ActionsAsync(Employee employee)
        {
            IReadOnlyList<string> rows = [];
            var chat = await ChatAsync(employee);
            await Journey.InTenantAsync(async db => rows = await db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(row => row.ChatId == chat.Id)
                .OrderBy(row => row.Id).Select(row => row.Kind + (row.ConsolidatedAtUtc == null ? "" : " cerrada") + " " + row.Details).ToListAsync(Ct));
            return rows;
        }

        internal async Task AttendWithAssistantAsync()
        {
            await using var scope = Host.Services.CreateAsyncScope();
            using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(Journey.Tenant);
            var attention = scope.ServiceProvider.GetRequiredService<IWhatsAppAttentionService>();
            var current = (await attention.GetAsync(Ct)).Value;
            var saved = await attention.SaveAsync(current with
            {
                Internal = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, current.Internal.Version),
            }, Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        internal async Task AllowAsync(Employee employee)
        {
            using var allowed = await WhatsAppEmployeeJourney.AllowAsync(employee);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            Queue.Lose(message => message is ResumeWhatsAppPersonQuestion);
        }

        public async ValueTask DisposeAsync()
        {
            Journey.Owner.Dispose();
            await Host.DisposeAsync();
        }
    }

    /// <summary>El modelo que clasifica. Guarda cada conversación que se le mostró.</summary>
    internal sealed class Classifier : IAssistantChannelProvider
    {
        internal ConcurrentQueue<string> Seen { get; } = new();
        internal string Answer { get; set; } = "question";
        /// <summary>Lo que propone el asistente de Internos, que usa el mismo proveedor que el clasificador.</summary>
        internal string Bot { get; set; } = """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Hola, ¿en qué te ayudo?"}]}""";

        public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages) => true;
        public Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct) =>
            Task.FromResult(Result.Success<IChatClient>(new Silent()));

        public Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
        {
            var classifies = messages[0].Text.Contains("clasificador", StringComparison.Ordinal);
            if (classifies) Seen.Enqueue(messages[^1].Text);
            return Task.FromResult(new AssistantChannelProviderResponse(classifies ? Answer : Bot, new AssistantCallUsage(10, 1, 0, 0, 0, 0, 0, false), null));
        }

        private sealed class Silent : IChatClient
        {
            public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();
            public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
                CancellationToken cancellationToken = default) => throw new NotSupportedException();
            public object? GetService(Type serviceType, object? serviceKey = null) => null;
            public void Dispose() { }
        }
    }

    /// <summary>Meta: acepta todo y guarda lo que llegó a cada teléfono.</summary>
    internal sealed class Cloud : HttpMessageHandler
    {
        private readonly ConcurrentQueue<(string To, string Text)> _sent = new();

        private readonly ConcurrentQueue<(string To, string Id, string Title)> _buttons = new();

        /// <summary>Los botones que llegaron a ese teléfono, en orden.</summary>
        internal IReadOnlyList<(string Id, string Title)> Buttons(string phone) =>
            [.. _buttons.Where(button => phone.EndsWith(button.To[^8..], StringComparison.Ordinal)).Select(button => (button.Id, button.Title))];

        private void Collect(string to, JsonElement body)
        {
            if (body.TryGetProperty("interactive", out var interactive) && interactive.TryGetProperty("action", out var action)
                && action.TryGetProperty("buttons", out var buttons))
                foreach (var reply in buttons.EnumerateArray().Select(button => button.GetProperty("reply")))
                    _buttons.Enqueue((to, reply.GetProperty("id").GetString()!, reply.GetProperty("title").GetString()!));
        }

        internal IReadOnlyList<string> To(string phone) => [.. _sent.Where(sent => phone.EndsWith(sent.To[^8..], StringComparison.Ordinal)).Select(sent => sent.Text)];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                using var body = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
                if (body.RootElement.TryGetProperty("to", out var to))
                {
                    _sent.Enqueue((to.GetString()!, Flatten(body.RootElement)));
                    Collect(to.GetString()!, body.RootElement);
                }
            }
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"messages\":[{\"id\":\"wamid.person." + Guid.NewGuid().ToString("N") + "\"}]}") };
        }

        private static string Flatten(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Object => string.Join('\n', value.EnumerateObject().Select(item => Flatten(item.Value))),
            JsonValueKind.Array => string.Join('\n', value.EnumerateArray().Select(Flatten)),
            JsonValueKind.String => value.GetString()!,
            _ => string.Empty,
        };
    }
}
