using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-87, con dos conexiones reales a PostgreSQL: mientras la recuperación de un turno retiene su trabajo con <c>FOR UPDATE</c>
/// (su transacción queda retenida antes del commit), «Detener» espera ese lock en vez de saltear la fila, y al soltarse lee el
/// turno ya cerrado: no responde un 404 falso. Con <c>SKIP LOCKED</c> no esperaría y respondería que el turno no existe.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantTurnStopRecoveryLockTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stopping_a_turn_while_its_recovery_holds_the_work_waits_for_it_and_does_not_answer_not_found()
    {
        // Retiene la primera transacción que cierra el trabajo: la de la recuperación, que ya guardó su cambio y no hizo commit.
        var hold = new CommitHold(context => context.ChangeTracker.Entries<AssistantTurnWork>().Any(entry => entry.Entity.IsTerminal));
        await using var session = await AssistantTurnTestSession.CreateAsync(workerEnabled: false, configure: hold.Install);
        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages", AssistantTurnTestSession.Body(conversation), Guid.NewGuid());
        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var start = await stream.NextAsync(Ct);
        Assert.Equal("start", start.Event);
        var turnId = start.Data.GetProperty("turnId").GetGuid();

        // La recuperación llega a su commit con el trabajo tomado; «Detener» corre hasta quedar esperando ese lock.
        var (recovery, stop) = await hold.RaceAsync(session.Host.Services,
            () => RecoverAsync(session, turnId), () => StopAsync(session, conversation.Id, turnId), Ct);

        Assert.Equal("Recovered", await recovery);
        Assert.Equal(nameof(HttpStatusCode.NoContent), await stop);
        using var scope = session.Host.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(session.TenantId!.Value);
        var work = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantTurnWork>().AsNoTracking()
            .SingleAsync(row => row.Id == turnId, Ct);
        // «Detener» leyó el turno que la recuperación ya había cerrado, y no lo volvió a tocar.
        Assert.Equal(AssistantTurnStatus.Failed, work.Status);
        Assert.False(work.StopRequested);
        Assert.Equal(0, session.Provider.Calls);
    }

    // El worker recupera un turno con el alcance de su organización y nada más.
    private static async Task<string> RecoverAsync(AssistantTurnTestSession session, Guid turnId)
    {
        using var scope = session.Host.Services.CreateScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(session.TenantId!.Value);
        var recovered = await scope.ServiceProvider.GetRequiredService<IAssistantTurnService>().RecoverAsync(turnId, Guid.NewGuid(), Ct);
        return recovered.IsSuccess ? "Recovered" : recovered.Error.Code;
    }

    private static async Task<string> StopAsync(AssistantTurnTestSession session, Guid conversationId, Guid turnId)
    {
        using var stop = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversationId:D}/turns/{turnId:D}/stop", "{}", Guid.NewGuid());
        using var stopped = await session.Client.SendAsync(stop, Ct);
        return stopped.StatusCode.ToString();
    }
}
