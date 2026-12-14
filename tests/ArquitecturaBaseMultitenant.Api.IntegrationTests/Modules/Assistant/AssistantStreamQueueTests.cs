using ArquitecturaBaseMultitenant.Api.Modules.Assistant;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-708: el stream muestra la espera cada vez que la consulta vuelve a esperar. Que en un momento no espere no es que
/// terminó: en curso, puede volver a pendiente si su copia se cae y otra toma su lugar.
/// </summary>
public sealed class AssistantStreamQueueTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_turn_that_waits_again_after_running_shows_its_wait_again()
    {
        var turnId = Guid.NewGuid();
        var service = new Reads(new(turnId, true, 2), null, null, new(turnId, true, 1));
        var queue = new AssistantStreamQueue(turnId, service);

        Assert.Equal(new AssistantQueueEventResponse(turnId, true, 2), await queue.NextAsync(Ct));
        Assert.Equal(new AssistantQueueEventResponse(turnId, false, 0), await queue.NextAsync(Ct));
        Assert.Null(await queue.NextAsync(Ct));
        Assert.Equal(new AssistantQueueEventResponse(turnId, true, 1), await queue.NextAsync(Ct));
    }

    private sealed class Reads(params AssistantQueueEventResponse?[] values) : IAssistantTurnQueueService
    {
        private int _next;

        public Task<Result<AssistantQueueEventResponse?>> ReadAsync(Guid turnId, CancellationToken ct) =>
            Task.FromResult(Result.Success(values[Math.Min(_next++, values.Length - 1)]));
    }
}
