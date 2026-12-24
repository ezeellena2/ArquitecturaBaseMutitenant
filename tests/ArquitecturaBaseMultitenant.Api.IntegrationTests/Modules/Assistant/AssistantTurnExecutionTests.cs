using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// B9 y B10 (KAN-426, ADR 0076 §4 y §5): comprueba que un turno creado corra de punta a punta por el mensaje durable
/// <see cref="ExecuteAssistantTurn"/> sobre la cola dedicada <c>assistant</c> sin worker de sondeo, que dos mensajes del
/// mismo turno lo ejecuten una sola vez, que un turno de la organización A corra bajo el actor de A, que el reclamo del
/// lease agende en la misma UoW un mensaje de guardia a <c>LeaseDuration</c> que recupera un turno huérfano, y que la red de
/// seguridad vuelva a correr turnos varados.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantTurnExecutionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Turn_created_in_organization_runs_via_dedicated_queue_without_polling_under_its_organization_actor()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync(
            access: "business",
            workerEnabled: true);

        var otherOrganizationId = await OrganizationJourney.StageAsync(session.Factory, session.Account, "Otra Organización", Ct);
        await AssistantTestData.EnableAsync(session.Factory, otherOrganizationId);
        Assert.NotEqual(session.TenantId, otherOrganizationId);

        session.Provider.Release();
        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(
            HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, "¿Qué pendientes tengo?"),
            Guid.NewGuid());

        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var terminal = await stream.TerminalAsync(Ct);

        Assert.Equal("done", terminal.Event);
        Assert.Equal(1, session.Provider.Calls);
        Assert.NotEmpty(session.Provider.Invocations);
        Assert.All(session.Provider.Invocations, invocation =>
        {
            Assert.Equal(session.Account.UserId, invocation.Owner);
            Assert.Equal(Access.Business, invocation.Access);
            Assert.Equal(session.TenantId, invocation.TenantId);
            Assert.False(invocation.HasHttpRequest);
            Assert.False(invocation.HasTransaction);
        });
    }

    [Fact]
    public async Task Two_messages_for_the_same_turn_execute_it_only_once()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync(
            access: "consumer",
            workerEnabled: false);

        session.Provider.Release();
        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(
            HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, "Turno duplicado"),
            Guid.NewGuid());

        using (var response = await session.OpenStreamAsync(send, Ct))
        {
            using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
            Assert.Equal("start", (await stream.NextAsync(Ct)).Event);
        }

        Guid turnId;
        await using (var readScope = session.Host.Services.CreateAsyncScope())
        {
            var work = await readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<AssistantTurnWork>()
                .AsNoTracking()
                .SingleAsync(row => row.OwnerUserId == session.Account.UserId, Ct);
            Assert.Equal(AssistantTurnStatus.Pending, work.Status);
            turnId = work.Id;
        }

        Assert.Equal(0, session.Provider.Calls);

        // Encola un segundo sobre para el mismo turno antes de levantar la réplica consumidora: así la cola dedicada ya tiene
        // dos mensajes del mismo turno listos a la vez cuando la réplica con TurnWorkerEnabled=true empieza a consumir.
        await using (var enqueueScope = session.Host.Services.CreateAsyncScope())
        {
            var queue = enqueueScope.ServiceProvider.GetRequiredService<IMessageQueue>();
            var unitOfWork = enqueueScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var enqueued = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new ExecuteAssistantTurn(turnId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(enqueued.IsSuccess);
        }

        await using var consumerReplica = session.Replica();
        using var _ = consumerReplica.CreateClient();

        await WaitForTurnCompleteAsync(consumerReplica.Services, turnId);
        await Task.Delay(250, Ct);

        Assert.Equal(1, session.Provider.Calls);
    }

    [Fact]
    public async Task An_audio_in_another_organization_does_not_block_or_duplicate_a_turn_rescue()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync(access: "business", workerEnabled: false);
        var other = await OrganizationJourney.StageAsync(session.Factory, session.Account, "Otra organización", Ct);
        Assert.NotEqual(session.TenantId, other);
        session.Provider.Release();
        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post, session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation), Guid.NewGuid());
        using (var response = await session.OpenStreamAsync(send, Ct))
        using (var stream = await AssistantSseTestReader.OpenAsync(response, Ct))
            Assert.Equal("start", (await stream.NextAsync(Ct)).Event);

        var services = session.Host.Services;
        const string contract = "assistant.execute-turn";
        var lost = Assert.Single(await DispatchTestEvents.PendingAsync(services, contract, Ct));
        var id = lost.Message.GetProperty("TurnId").GetGuid();
        await DispatchTestEvents.TakeAsync(services, contract, lost.EventId, Ct);
        await using (var scope = services.CreateAsyncScope())
        {
            var provider = scope.ServiceProvider;
            using var tenant = provider.GetRequiredService<ITenantScope>().Enter(other);
            var queue = provider.GetRequiredService<IMessageQueue>();
            var result = await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new TranscribeAssistantAudio(other, Guid.NewGuid()), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
        }

        var startup = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var participant = ActivatorUtilities.CreateInstance<AssistantTurnSafetyNetParticipant>(services);
        await participant.RunAsync(startup, Ct);
        await participant.RunAsync(startup, Ct);
        var rescued = Assert.Single(await DispatchTestEvents.PendingAsync(services, contract, Ct));
        Assert.Equal(id, rescued.Message.GetProperty("TurnId").GetGuid());
        Assert.Single(await DispatchTestEvents.PendingAsync(services, "assistant.transcribe-audio", Ct));
        await using var replica = session.Replica();
        using var client = replica.CreateClient();
        await WaitForTurnCompleteAsync(replica.Services, id);
        Assert.Equal(1, session.Provider.Calls);
        Assert.All(session.Provider.Invocations, call => Assert.Equal(session.TenantId, call.TenantId));
    }

    [Fact]
    public async Task Stranded_pending_turn_and_expired_lease_running_turn_are_reenqueued_by_rescue_job()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync(
            access: "consumer",
            workerEnabled: false);

        session.Provider.Release();
        var pendingConversation = await session.ConversationAsync();
        var expiredLeaseConversation = await session.ConversationAsync();

        foreach (var (conversation, text) in new[]
        {
            (pendingConversation, "Turno varado pendiente"),
            (expiredLeaseConversation, "Turno con lease vencido"),
        })
        {
            using var send = AssistantTurnTestSession.Request(
                HttpMethod.Post,
                session.Path + $"/conversations/{conversation.Id:D}/messages",
                AssistantTurnTestSession.Body(conversation, text),
                Guid.NewGuid());
            using var response = await session.OpenStreamAsync(send, Ct);
            using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
            Assert.Equal("start", (await stream.NextAsync(Ct)).Event);
        }

        const string messageType = "assistant.execute-turn";
        var lost = await DispatchTestEvents.PendingAsync(session.Host.Services, messageType, Ct);
        Assert.Equal(2, lost.Count);
        foreach (var item in lost) await DispatchTestEvents.TakeAsync(session.Host.Services, messageType, item.EventId, Ct);

        Guid pendingTurnId = Guid.Empty;
        Guid expiredLeaseTurnId = Guid.Empty;
        await using (var tamperScope = session.Host.Services.CreateAsyncScope())
        {
            var db = tamperScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var nowUtc = tamperScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var unitOfWork = tamperScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var updated = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var works = await db.Set<AssistantTurnWork>()
                    .Where(row => row.OwnerUserId == session.Account.UserId)
                    .OrderBy(row => row.CreatedAtUtc)
                    .ToArrayAsync(ct);
                Assert.Equal(2, works.Length);

                pendingTurnId = works[0].Id;
                expiredLeaseTurnId = works[1].Id;

                db.Entry(works[0]).Property(row => row.CreatedAtUtc).CurrentValue = nowUtc.AddMinutes(-2);

                Assert.True(works[1].Claim(Guid.NewGuid(), nowUtc.AddMinutes(-3), TimeSpan.FromSeconds(45)));
                db.Entry(works[1]).Property(row => row.CreatedAtUtc).CurrentValue = nowUtc.AddMinutes(-3);
                db.Entry(works[1]).Property(row => row.LeaseExpiresAtUtc).CurrentValue = nowUtc.AddSeconds(-5);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(updated.IsSuccess, updated.Error.Code);
        }

        // El despertador de una copia que arrancó antes de que se crearan los dos turnos no los toca: los atiende la copia
        // viva que ya recibía pedidos mientras el despertador corría (KAN-712). Solo rescata lo anterior a su arranque.
        // Ninguna copia consume todavía, así que lo que encolara quedaría en la cola.
        await using (var startupScope = session.Host.Services.CreateAsyncScope())
        {
            var startedAtUtc = startupScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-5);
            await ActivatorUtilities.CreateInstance<AssistantTurnSafetyNetParticipant>(startupScope.ServiceProvider)
                .RunAsync(startedAtUtc, Ct);
            Assert.Empty(await DispatchTestEvents.PendingAsync(session.Host.Services, messageType, Ct));
        }

        await using var consumerReplica = session.Replica();
        using var _ = consumerReplica.CreateClient();

        // Con los sobres iniciales borrados, la réplica consumidora todavía no tomó ninguno de los dos turnos.
        await Task.Delay(200, Ct);
        Assert.Equal(0, session.Provider.Calls);

        // La red de seguridad corre desde una réplica con TurnWorkerEnabled=false y vuelve a encolar ambos turnos hacia la cola compartida.
        await using (var rescueScope = session.Host.Services.CreateAsyncScope())
        {
            await ActivatorUtilities.CreateInstance<AssistantTurnSafetyNetParticipant>(rescueScope.ServiceProvider)
                .RunAsync(startedAtUtc: null, Ct);
        }

        await WaitForTurnCompleteAsync(consumerReplica.Services, pendingTurnId);
        await WaitForTurnCompleteAsync(consumerReplica.Services, expiredLeaseTurnId);

        Assert.Equal(2, session.Provider.Calls);
    }

    [Fact]
    public async Task Claiming_a_turn_schedules_a_lease_guard_in_the_same_uow_that_recovers_an_orphaned_turn()
    {
        static void ConfigureShortLease(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureServices(services => services.PostConfigure<AssistantOptions>(options =>
            {
                options.LeaseDuration = TimeSpan.FromSeconds(2);
                options.LeaseHeartbeatInterval = TimeSpan.FromSeconds(1);
                options.ReservationLeaseDuration = TimeSpan.FromSeconds(1);
            }));
        }

        await using var session = await AssistantTurnTestSession.CreateAsync(
            access: "business",
            workerEnabled: false,
            configure: ConfigureShortLease);

        session.Provider.Release();
        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(
            HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, "Turno con guardia de lease"),
            Guid.NewGuid());
        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        Assert.Equal("start", (await stream.NextAsync(Ct)).Event);

        Guid turnId = Guid.Empty;
        await using (var claimScope = session.Host.Services.CreateAsyncScope())
        {
            var db = claimScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            const string messageType = "assistant.execute-turn";
            var initial = Assert.Single(await DispatchTestEvents.PendingAsync(session.Host.Services, messageType, Ct));
            Assert.Null(initial.DeliveryAt);
            await DispatchTestEvents.TakeAsync(session.Host.Services, messageType, initial.EventId, Ct);

            var work = await db.Set<AssistantTurnWork>().AsNoTracking()
                .SingleAsync(row => row.OwnerUserId == session.Account.UserId, Ct);
            turnId = work.Id;

            var discovery = await claimScope.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>()
                .ReserveAsync(turnId, Ct);
            Assert.True(discovery.IsSuccess);
            Assert.NotNull(discovery.Value);

            var actor = await claimScope.ServiceProvider
                .GetRequiredService<Application.Interfaces.Integrations.Request.IExecutionActorFactory>()
                .RevalidateAsync(discovery.Value!.Actor, Ct);
            Assert.True(actor.IsSuccess);
            using var entered = claimScope.ServiceProvider
                .GetRequiredService<Application.Interfaces.Integrations.Request.IExecutionActorScope>()
                .Enter(actor.Value);

            // Simula una réplica que reclama el lease (agendando la guardia en la misma UoW) y muere antes de llamar al proveedor.
            var claimed = await claimScope.ServiceProvider.GetRequiredService<IAssistantTurnService>()
                .ClaimAsync(turnId, discovery.Value.LeaseId!.Value, Ct);
            Assert.True(claimed.IsSuccess, claimed.IsFailure ? claimed.Error.Code : string.Empty);

            // El evento conserva la fecha programada aun después de publicarse en RabbitMQ.
            async Task<int> CountGuardsAsync()
            {
                var guards = await DispatchTestEvents.PendingAsync(session.Host.Services, messageType, Ct);
                Assert.All(guards, row => Assert.NotNull(row.DeliveryAt));
                return guards.Count;
            }
            Assert.Equal(1, await CountGuardsAsync());

            // KAN-709: los latidos renuevan el lease sin sumar guardias; queda una sola viva por turno.
            var turnService = claimScope.ServiceProvider.GetRequiredService<IAssistantTurnService>();
            for (var beat = 0; beat < 3; beat++)
                Assert.True((await turnService.HeartbeatAsync(turnId, discovery.Value.LeaseId!.Value, Ct)).IsSuccess);
            Assert.Equal(1, await CountGuardsAsync());
        }

        // Levanta una réplica consumidora: sin señal inicial ni cron de rescate, la guardia agendada a los 2 s retoma y completa el turno.
        // Con el lease normal: con el de 2 s, en una máquina cargada vence mientras la réplica todavía está respondiendo.
        await using var consumerReplica = session.Replica();
        using var _ = consumerReplica.CreateClient();

        await WaitForTurnCompleteAsync(consumerReplica.Services, turnId);
        Assert.Equal(1, session.Provider.Calls);
    }

    private static async Task WaitForTurnCompleteAsync(IServiceProvider services, Guid turnId)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var scope = services.CreateAsyncScope();
            var current = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<AssistantTurnWork>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == turnId, Ct);
            if (current.Status == AssistantTurnStatus.Complete)
            {
                return;
            }

            await Task.Delay(50, Ct);
        }

        await using var finalScope = services.CreateAsyncScope();
        var finalState = await finalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<AssistantTurnWork>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == turnId, Ct);
        Assert.Equal(AssistantTurnStatus.Complete, finalState.Status);
    }
}
