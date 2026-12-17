using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// ADR 0080 (KAN-705 y KAN-706), «el bot primero»: Acme recibe 20 audios con el proveedor de voz lento y Bosque, un texto.
/// Los audios van a la cola de transcripciones con un solo turno de Acme; el bot de Bosque queda en la suya, agendado para
/// dentro de los 4 s de la ráfaga, y contesta mientras el turno de Acme sigue transcribiendo. El turno de Acme transcribe un
/// tramo y vuelve al final, otra vez uno solo; un turno de más termina sin trabajar y el rescate retoma uno perdido.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppTurnFairnessTests(ApiFactory factory)
{
    private const int AcmeAudios = 20;
    private static readonly OrganizationTurnEnvelopes AudioTurns = new("whatsapptranscription", "whatsapp.transcribe-chat-audios");
    private static readonly OrganizationTurnEnvelopes BotTurns = new("whatsappassistant", "whatsapp.run-assistant-turns");
    private static byte[] Audio => "audio de prueba"u8.ToArray();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Twenty_slow_audios_of_one_organization_do_not_hold_back_the_bot_of_another()
    {
        var speech = new SlowSpeech(TimeSpan.FromSeconds(2));
        var agent = new Agent(TimeSpan.Zero);
        await using var graph = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings:
            new Dictionary<string, string> { ["Speech:OpenAI:ApiKey"] = "simulated-key" });
        await using var cloud = graph.WithFakeCloud();
        await using var host = cloud.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAssistantSpeechClient>(speech);
            services.AddSingleton<IConversationAgent>(agent);
            services.AddSingleton<IConversationAgentReader>(agent);
        }));
        using var acmeOwner = WhatsAppAttentionJourney.Client(host);
        using var bosqueOwner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (_, acme) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, acmeOwner, Ct);
        var (_, bosque) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, bosqueOwner, Ct);
        var acmeNumber = await ConnectWithAssistantAsync(host, acmeOwner, acme);
        var bosqueNumber = await ConnectWithAssistantAsync(host, bosqueOwner, bosque);

        // Acme: un cliente manda un texto y después 20 audios; cada audio espera su transcripción y no arma ráfaga del bot.
        var acmeCustomer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, acmeNumber, acmeCustomer, "Hola", Ct);
        var acmeChat = await InTenantAsync(host, acme, sp => Db(sp).Set<WhatsAppChat>().AsNoTracking()
            .Where(chat => chat.WaId == acmeCustomer).Select(chat => chat.Id).SingleAsync(Ct));
        for (var audio = 0; audio < AcmeAudios; audio++) await ReceiveAudioAsync(host, acme, acmeChat);
        Assert.Equal(AcmeAudios, await PendingAudiosAsync(host, acme));
        Assert.Single(await AudioTurns.QueuedAsync(host, acme, Ct));
        // El texto de Acme dejó su ráfaga y un solo turno del bot; los audios no le suman turnos en esa cola.
        Assert.Single(await BotTurns.QueuedAsync(host, acme, Ct));

        // Bosque: un texto arma su ráfaga y su turno del bot, en su cola, agendado para cuando la ráfaga se calma (4 s).
        var before = host.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var bosqueCustomer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, bosqueNumber, bosqueCustomer, "Consulta", Ct);
        var bosqueChat = await InTenantAsync(host, bosque, sp => Db(sp).Set<WhatsAppChat>().AsNoTracking()
            .Where(chat => chat.WaId == bosqueCustomer).Select(chat => chat.Id).SingleAsync(Ct));
        var bosqueTurn = Assert.Single(await BotTurns.QueuedAsync(host, bosque, Ct));
        Assert.True(bosqueTurn.ExecutionTime is null || bosqueTurn.ExecutionTime < before.AddSeconds(5),
            $"The bot turn of Bosque starts at {bosqueTurn.ExecutionTime:O}, more than 5 s after {before:O}.");
        Assert.Empty(await AudioTurns.QueuedAsync(host, bosque, Ct));

        // La cola de transcripciones atiende a Acme mientras el bot de Bosque contesta en la suya, sin esperar los audios.
        var acmeTurn = AudioTurns.RunQueuedAsync(host, acme, id => new TranscribeWhatsAppChatAudios(acme, id), Ct);
        await DueNowAsync(host, bosque);
        var elapsed = Stopwatch.StartNew();
        Assert.True((await BotTurns.RunQueuedAsync(host, bosque, id => new RunWhatsAppAssistantTurns(bosque, id), Ct)).IsSuccess);
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(5), $"The bot turn of Bosque took {elapsed.Elapsed}.");
        Assert.Equal(1, agent.ProposalsFor(bosqueChat));
        Assert.False(acmeTurn.IsCompleted, "The audio turn of Acme was expected to be still transcribing.");

        // El turno de Acme transcribe un tramo de 3 y vuelve al final de su cola: otra vez uno solo.
        Assert.True((await acmeTurn).IsSuccess);
        Assert.Equal(3, speech.Calls);
        Assert.Equal(AcmeAudios - 3, await PendingAudiosAsync(host, acme));
        Assert.Single(await AudioTurns.QueuedAsync(host, acme, Ct));

        // Un turno de más (con el id de una marca vieja, o de la versión anterior, sin id) termina sin transcribir.
        Assert.True((await OrganizationTurnEnvelopes.RunAsync(host, acme, new TranscribeWhatsAppChatAudios(acme, Guid.NewGuid()), Ct)).IsSuccess);
        Assert.True((await OrganizationTurnEnvelopes.RunAsync(host, acme, new TranscribeWhatsAppChatAudios(acme), Ct)).IsSuccess);
        Assert.Equal(3, speech.Calls);

        // El turno se pierde y su marca vence: el rescate lo vuelve a encolar para Acme y a Bosque no le suma nada.
        foreach (var lost in await AudioTurns.QueuedAsync(host, acme, Ct))
        {
            await AudioTurns.RemoveAsync(host, lost, Ct);
            await using var scope = host.Services.CreateAsyncScope();
            using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(acme);
            await scope.ServiceProvider.GetRequiredService<Application.Interfaces.Integrations.Messaging.IOrganizationTurnQueue>()
                .ReleaseAsync(new TranscribeWhatsAppChatAudios(acme, lost.TurnId), Ct);
        }

        await InTenantAsync(host, acme, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            await Db(sp).Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatMessages" SET "NextAttemptAtUtc" = now() - interval '3 minutes'
                WHERE "TenantId" = {acme} AND "NextAttemptAtUtc" IS NOT NULL
                """, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        await using (var rescue = host.Services.CreateAsyncScope())
            await rescue.ServiceProvider.GetServices<ILocalDispatchRecovery>().OfType<WhatsAppTurnRescueJob>().Single().RecoverAsync(Ct);
        Assert.Single(await AudioTurns.QueuedAsync(host, acme, Ct));
        Assert.Empty(await AudioTurns.QueuedAsync(host, bosque, Ct));
        Assert.Empty(await BotTurns.QueuedAsync(host, bosque, Ct));
    }

    [Fact]
    public async Task Ten_chats_of_one_organization_are_answered_several_at_a_time_and_another_does_not_wait_behind_them()
    {
        var agent = new Agent(TimeSpan.Zero);
        await using var graph = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var cloud = graph.WithFakeCloud();
        await using var host = cloud.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IConversationAgent>(agent);
            services.AddSingleton<IConversationAgentReader>(agent);
        }));
        using var acmeOwner = WhatsAppAttentionJourney.Client(host);
        using var bosqueOwner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (_, acme) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, acmeOwner, Ct);
        var (_, bosque) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, bosqueOwner, Ct);
        var acmeNumber = await ConnectWithAssistantAsync(host, acmeOwner, acme);
        var bosqueNumber = await ConnectWithAssistantAsync(host, bosqueOwner, bosque);

        // Diez clientes de Acme escriben a la vez: diez ráfagas en sus chats y un turno por carril, cuatro como mucho.
        for (var chat = 0; chat < 10; chat++)
            await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, acmeNumber, WhatsAppAttentionJourney.NewPhone(), "Consulta", Ct);
        var bosqueCustomer = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, bosqueNumber, bosqueCustomer, "Consulta", Ct);
        var bosqueChat = await InTenantAsync(host, bosque, sp => Db(sp).Set<WhatsAppChat>().AsNoTracking()
            .Where(chat => chat.WaId == bosqueCustomer).Select(chat => chat.Id).SingleAsync(Ct));
        // La IA retiene las llamadas de Acme hasta que entre la de Bosque (o venza la espera): Acme no puede terminar antes.
        agent.HoldUntil(bosqueChat);
        var acmeTurns = await BotTurns.QueuedAsync(host, acme, Ct);
        Assert.Equal(WhatsAppQueuedMessageContributor.AssistantLanesPerOrganization, acmeTurns.Count);
        Assert.Equal(Enumerable.Range(0, acmeTurns.Count), acmeTurns.Select(turn => turn.Lane).Order());
        var bosqueTurn = Assert.Single(await BotTurns.QueuedAsync(host, bosque, Ct));

        // Pasan los 4 s de calma y la cola corre los cinco turnos a la vez, con la IA lenta.
        await DueNowAsync(host, acme);
        await DueNowAsync(host, bosque);
        var runs = acmeTurns.Select(turn => RunTurnAsync(host, acme, turn)).ToList();
        var bosqueDone = RunTurnAsync(host, bosque, bosqueTurn);
        runs.Add(bosqueDone);
        var results = await Task.WhenAll(runs);
        // Si la compuerta venció sin Bosque y tres llamadas de Acme adentro, la prueba lo dice antes que cualquier cuenta.
        Assert.Null(agent.GateFailure);
        Assert.True((await bosqueDone).IsSuccess);
        Assert.All(results, result => Assert.True(result.IsSuccess));

        // Varios chats de Acme se contestaron a la vez, y Bosque no esperó a que terminaran todos.
        Assert.True(agent.MaxInFlight > 2, $"At most {agent.MaxInFlight} bursts ran at the same time.");
        Assert.Equal(1, agent.ProposalsFor(bosqueChat));
        // La cuenta de Acme se anota cuando la IA recibe a Bosque, no cuando termina su turno.
        Assert.True(agent.AnsweredWhenReleased < 10, $"Bosque reached the AI after {agent.AnsweredWhenReleased} chats of Acme.");
        Assert.Equal(11, agent.Proposals);
        Assert.Equal(0, await InTenantAsync(host, acme, sp => Db(sp).Set<WhatsAppChat>().AsNoTracking()
            .CountAsync(chat => chat.AssistantBurstMessageId != null, Ct)));
        // Un carril que cortó su tramo con ráfagas vencidas vuelve al final de la cola, y uno que terminó mientras otro tenía una
        // ráfaga reclamada agenda su vuelta para cuando vence ese reclamo (por si la copia del otro se cae). Son a lo sumo uno
        // por carril y, al llegar, no encuentran nada que contestar.
        var leftovers = await BotTurns.QueuedAsync(host, acme, Ct);
        Assert.True(leftovers.Count <= WhatsAppQueuedMessageContributor.AssistantLanesPerOrganization);
        foreach (var leftover in leftovers) Assert.True((await RunTurnAsync(host, acme, leftover)).IsSuccess);
        Assert.Equal(11, agent.Proposals);
    }

    /// <summary>Corre un turno del bot encolado como la cola: lo saca y lo consume con su id y su carril.</summary>
    private static async Task<Result> RunTurnAsync(WebApplicationFactory<Program> host, Guid tenantId,
        OrganizationTurnEnvelopes.QueuedTurn turn)
    {
        await BotTurns.RemoveAsync(host, turn, Ct);
        return await OrganizationTurnEnvelopes.RunAsync(host, tenantId,
            new RunWhatsAppAssistantTurns(tenantId, turn.TurnId, turn.Lane), Ct);
    }

    private static async Task<string> ConnectWithAssistantAsync(WebApplicationFactory<Program> host, HttpClient owner, Guid tenantId)
    {
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(host.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        await InTenantAsync(host, tenantId, async sp =>
        {
            var attention = sp.GetRequiredService<IWhatsAppAttentionService>();
            var settings = (await attention.GetAsync(Ct)).Value;
            Assert.True((await attention.SaveAsync(settings with
            {
                Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
            }, Ct)).IsSuccess);
            return true;
        });
        return number;
    }

    /// <summary>Un audio que llega ya guardado y queda esperando su transcripción, como lo deja la descarga.</summary>
    private static Task<bool> ReceiveAudioAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid chatId) =>
        InTenantAsync(host, tenantId, async sp =>
        {
            var nowUtc = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var bytes = Audio;
            await using var stream = new MemoryStream(bytes);
            var stored = await sp.GetRequiredService<IFileStore>().PutAsync(new FileObject(Guid.NewGuid(), "audio/ogg", bytes.Length,
                FileJournal.Category, tenantId), stream, Ct);
            var file = StoredFile.Create(new StoredFileData(WhatsAppChatMediaPolicy.Use, stored.StorageKey, null, "audio.ogg",
                "audio/ogg", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), null, null), nowUtc);
            var message = WhatsAppChatMessage.Inbound(chatId, "wamid.audio." + Guid.NewGuid().ToString("N"), null, WhatsAppMediaKind.Audio, nowUtc);
            var link = WhatsAppChatFile.Inbound(message, "fake-media", "audio/ogg", null, null);
            link.Store(file.Id);
            return (await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var chat = await sp.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, ct);
                chat!.RecordInbound(nowUtc, null);
                Db(sp).AddRange(file, message, link);
                await sp.GetRequiredService<WhatsAppTranscriptionIssuer>().ScheduleAsync(tenantId, message, chatId, message.Id, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess;
        });

    private static Task<int> PendingAudiosAsync(WebApplicationFactory<Program> host, Guid tenantId) =>
        InTenantAsync(host, tenantId, sp => Db(sp).Set<WhatsAppChatMessage>().AsNoTracking()
            .CountAsync(message => message.MediaKind == WhatsAppMediaKind.Audio && message.NextAttemptAtUtc != null, Ct));

    /// <summary>Pasaron los 4 s de calma: la ráfaga de la organización vence ahora.</summary>
    private static Task<Result> DueNowAsync(WebApplicationFactory<Program> host, Guid tenantId) =>
        InTenantAsync(host, tenantId, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            await Db(sp).Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChats" SET "TurnDueAtUtc" = date_trunc('milliseconds', now()) - interval '1 second',
                    "NextAttemptAtUtc" = date_trunc('milliseconds', now()) - interval '1 second'
                WHERE "TenantId" = {tenantId} AND "AssistantBurstMessageId" IS NOT NULL
                """, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));

    private static async Task<T> InTenantAsync<T>(WebApplicationFactory<Program> host, Guid tenantId, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await work(scope.ServiceProvider);
    }

    private static ApplicationDbContext Db(IServiceProvider sp) => sp.GetRequiredService<ApplicationDbContext>();

    private sealed class SlowSpeech(TimeSpan delay) : IAssistantSpeechClient
    {
        private int _calls;
        internal int Calls => Volatile.Read(ref _calls);
        public bool CanTranscribe(string mediaType) => mediaType == "audio/ogg";

        public async Task<AssistantChannelProviderResponse> TranscribeAsync(Stream audio, string mediaType, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            await Task.Delay(delay, cancellationToken);
            return new("Necesito ayuda.", new AssistantCallUsage(100, 10, 0, 0, 0, 0, 0, CacheBreakdownComplete: true), null);
        }
    }

    private sealed class Agent(TimeSpan delay) : IConversationAgent, IConversationAgentReader
    {
        private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(30);
        private readonly TaskCompletionSource _gateOpen = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private const int HeldBeforeRelease = 3;
        private readonly TaskCompletionSource _othersInside = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Guid? _releaser;
        private int _othersInFlight;
        private int _answeredWhenReleased = -1;
        private int _inFlight;
        private string? _gateFailure;

        /// <summary>Cuántas respuestas había cuando llegó la llamada que suelta la compuerta; -1 si no llegó.</summary>
        internal int AnsweredWhenReleased => Volatile.Read(ref _answeredWhenReleased);

        /// <summary>Por qué la compuerta venció sin abrirse; null si se abrió con Bosque y tres llamadas de Acme adentro.</summary>
        internal string? GateFailure => Volatile.Read(ref _gateFailure);

        /// <summary>Retiene toda llamada hasta que llegue la de <paramref name="chatId"/>, que pasa y abre la compuerta.</summary>
        internal void HoldUntil(Guid chatId) => _releaser = chatId;

        // Una espera vencida no abre la compuerta: anota el motivo, hace fallar a las que esperan y corta esta llamada.
        private async Task WaitOrFailAsync(Task signal, string failure, CancellationToken ct)
        {
            try
            {
                await signal.WaitAsync(GateTimeout, ct);
            }
            catch (TimeoutException)
            {
                Interlocked.CompareExchange(ref _gateFailure, failure, null);
                var exception = new InvalidOperationException(GateFailure);
                _gateOpen.TrySetException(exception);
                throw exception;
            }
        }
        private int _maxInFlight;
        internal int MaxInFlight => Volatile.Read(ref _maxInFlight);

        internal int Proposals
        {
            get
            {
                lock (_gate) return _proposals.Values.Sum();
            }
        }

        private readonly Guid _caseId = Guid.NewGuid();
        private readonly Guid _agentId = Guid.NewGuid();
        private readonly Lock _gate = new();
        private readonly Dictionary<Guid, int> _proposals = [];

        internal int ProposalsFor(Guid chatId)
        {
            lock (_gate) return _proposals.GetValueOrDefault(chatId);
        }

        public async Task<Result<ConversationProposal>> ProposeAsync(ConversationTurn turn, CancellationToken ct)
        {
            var running = Interlocked.Increment(ref _inFlight);
            int seen;
            while (running > (seen = Volatile.Read(ref _maxInFlight)) && Interlocked.CompareExchange(ref _maxInFlight, running, seen) != seen)
            {
            }

            try
            {
                if (_releaser is { } releaser)
                {
                    // La llamada del chat que suelta anota cuántas respuestas había apenas entra, espera a que haya tres de
                    // las demás adentro (así el orden de llegada no decide MaxInFlight) y abre la compuerta para siempre; las
                    // demás esperan. Cada espera vence a los 30 s: si vence, la prueba falla con el motivo, sin abrirla.
                    if (turn.ChannelConversationId == releaser)
                    {
                        if (Interlocked.CompareExchange(ref _answeredWhenReleased, Proposals, -1) == -1)
                        {
                            await WaitOrFailAsync(_othersInside.Task, $"Bosque reached the AI but fewer than {HeldBeforeRelease} calls of Acme were inside after {GateTimeout.TotalSeconds} s.", ct);
                            _gateOpen.TrySetResult();
                        }
                    }
                    else if (Interlocked.Increment(ref _othersInFlight) >= HeldBeforeRelease) _othersInside.TrySetResult();

                    await WaitOrFailAsync(_gateOpen.Task, $"The gate did not open after {GateTimeout.TotalSeconds} s: Bosque never reached the AI with {HeldBeforeRelease} calls of Acme inside.", ct);
                }

                if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }

            lock (_gate) _proposals[turn.ChannelConversationId] = _proposals.GetValueOrDefault(turn.ChannelConversationId) + 1;
            return new ConversationProposal([new(_caseId, ConversationActionKind.ExactReply, null, "Otro texto", null, [], [])]);
        }

        public Task<Result<string>> SuggestReplyAsync(ConversationTurn turn, CancellationToken ct) =>
            Task.FromResult<Result<string>>("Te puedo ayudar.");

        public Task<Result<ConversationAgentConfig>> GetAsync(Guid? agentId, CancellationToken ct) =>
            Task.FromResult<Result<ConversationAgentConfig>>(new ConversationAgentConfig(new("Asistente", "", "", "", "", "", "Te paso con una persona."),
                [new(_caseId, "Consulta", "Respondé una consulta", ConversationCaseAudience.Both, ConversationInputKind.Any,
                    new(ConversationActionKind.ExactReply, null, "Respuesta configurada", null), 0, true)],
                new(new(200, 2, 1, null), new(200, 2, 1, null)), 1, null, null));

        public Task<bool> HasMultipleActiveAsync(CancellationToken ct) => Task.FromResult(false);

        public Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct) => Task.FromResult(agentId == _agentId);

        public Task<Result<PagedResult<ConversationAgentIdentity>>> ListAsync(ConversationAgentListRequest request, CancellationToken ct) =>
            Task.FromResult<Result<PagedResult<ConversationAgentIdentity>>>(
                new PagedResult<ConversationAgentIdentity>([new(_agentId, "Asistente", IsPrimary: true, IsActive: true)], request.Page, request.PageSize, 1));

        public Task<Result<ConversationAgentFilterCounts>> CountAsync(string? search, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ConversationAgentIdentity>>([]);
    }
}
