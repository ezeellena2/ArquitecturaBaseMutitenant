using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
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
/// mismo turno lo ejecuten una sola vez, que un turno de la organización A corra bajo el actor de A, y que el rescate por
/// minuto (<see cref="AssistantTurnRescueJob"/>) vuelva a correr un turno <c>Pending</c> varado y uno <c>Running</c> con
/// lease vencido de más de un minuto.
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

        Guid pendingTurnId = Guid.Empty;
        Guid expiredLeaseTurnId = Guid.Empty;
        await using (var tamperScope = session.Host.Services.CreateAsyncScope())
        {
            var db = tamperScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var nowUtc = tamperScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var unitOfWork = tamperScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var updated = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // Borra los sobres iniciales de la cola dedicada para simular que la señal original se perdió o ya se consumió
                // antes de que cayera la copia que tenía el lease.
                var messageType = "assistant.execute-turn";
                await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_assistant;", ct);
                await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_incoming_envelopes WHERE message_type = {messageType};", ct);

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

        await using var consumerReplica = session.Replica();
        using var _ = consumerReplica.CreateClient();

        // Con los sobres iniciales borrados, la réplica consumidora todavía no tomó ninguno de los dos turnos.
        await Task.Delay(200, Ct);
        Assert.Equal(0, session.Provider.Calls);

        // El rescate corre desde una réplica con TurnWorkerEnabled=false y vuelve a encolar ambos turnos hacia la cola compartida.
        await using (var rescueScope = session.Host.Services.CreateAsyncScope())
        {
            await rescueScope.ServiceProvider.GetRequiredService<AssistantTurnRescueJob>().RunAsync(Ct);
        }

        await WaitForTurnCompleteAsync(consumerReplica.Services, pendingTurnId);
        await WaitForTurnCompleteAsync(consumerReplica.Services, expiredLeaseTurnId);

        Assert.Equal(2, session.Provider.Calls);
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
