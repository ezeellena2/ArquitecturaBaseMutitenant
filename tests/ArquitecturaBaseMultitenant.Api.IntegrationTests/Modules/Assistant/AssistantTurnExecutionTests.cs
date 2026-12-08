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
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// B9 (KAN-426, ADR 0076 §4): comprueba que un turno creado corra de punta a punta por el mensaje durable
/// <see cref="ExecuteAssistantTurn"/> sobre la cola dedicada <c>assistant</c> sin ningún worker de sondeo, que dos
/// mensajes del mismo turno lo ejecuten una sola vez, y que un turno de la organización A corra bajo el actor de A.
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
            workerEnabled: true,
            configure: RemoveTurnPollingWorker);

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
            workerEnabled: false,
            configure: RemoveTurnPollingWorker);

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

        await using var consumerReplica = session.Replica().WithWebHostBuilder(RemoveTurnPollingWorker);
        using var _ = consumerReplica.CreateClient();

        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var scope = consumerReplica.Services.CreateAsyncScope();
            var current = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<AssistantTurnWork>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == turnId, Ct);
            if (current.Status == AssistantTurnStatus.Complete)
            {
                break;
            }

            await Task.Delay(50, Ct);
        }

        // Deja drenar el segundo sobre antes de comprobar que el proveedor recibió una única llamada.
        await Task.Delay(250, Ct);

        await using (var verifyScope = consumerReplica.Services.CreateAsyncScope())
        {
            var finished = await verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<AssistantTurnWork>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == turnId, Ct);
            Assert.Equal(AssistantTurnStatus.Complete, finished.Status);
        }

        Assert.Equal(1, session.Provider.Calls);
    }

    private static void RemoveTurnPollingWorker(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            for (var index = services.Count - 1; index >= 0; index--)
            {
                if (services[index].ServiceType == typeof(IHostedService)
                    && services[index].ImplementationType == typeof(AssistantTurnWorker))
                {
                    services.RemoveAt(index);
                }
            }
        });
}
