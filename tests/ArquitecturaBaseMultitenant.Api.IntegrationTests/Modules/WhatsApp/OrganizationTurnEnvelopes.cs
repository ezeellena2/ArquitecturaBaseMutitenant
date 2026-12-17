using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los turnos de una organización encolados en una cola de WhatsApp (ADR 0080), leídos del sobre: en las pruebas la cola no se
/// consume sola, así que cada prueba corre el turno encolado con su id, como lo haría la cola, y con él su marca de turno
/// vigente. <paramref name="Queue"/> es la cola y <paramref name="Identity"/>, el mensaje del turno.
/// </summary>
internal sealed record OrganizationTurnEnvelopes(string Queue, string Identity)
{
    /// <summary>Los turnos encolados de la organización, inmediatos y agendados sin efecto confirmado.</summary>
    internal async Task<IReadOnlyList<QueuedTurn>> QueuedAsync(WebApplicationFactory<Program> host, Guid? tenantId, CancellationToken ct)
    {
        var rows = await DispatchTestEvents.PendingAsync(host.Services, Identity, ct);
        Assert.All(rows, row => Assert.Equal(Queue, row.Queue));
        return [.. rows.Where(row => row.TenantId == tenantId)
            .Select(row => new QueuedTurn(row.EventId, row.DeliveryAt.HasValue, row.DeliveryAt, row.TenantId,
                row.Message.GetProperty("TurnId").GetGuid(), row.Message.TryGetProperty("Lane", out var lane) ? lane.GetInt32() : 0))];
    }

    /// <summary>
    /// Corre el turno encolado de la organización como la cola: lo saca y lo consume con su id. Si no hay ninguno en la cola,
    /// corre uno nuevo, como el rescate.
    /// </summary>
    internal async Task<Result> RunQueuedAsync<TTurn>(WebApplicationFactory<Program> host, Guid tenantId, Func<Guid, TTurn> create,
        CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        var queued = await QueuedAsync(host, tenantId, ct);
        Assert.True(queued.Count <= 1, $"An organization has at most one queued {Identity} turn.");
        var turn = queued.Count == 1 ? queued[0] : null;
        if (turn is not null) await RemoveAsync(host, turn, ct);
        return await RunAsync(host, tenantId, create(turn?.TurnId ?? Guid.NewGuid()), ct);
    }

    /// <summary>Consume <paramref name="turn"/> en el alcance de su organización, sin pasar por la cola.</summary>
    internal static async Task<Result> RunAsync<TTurn>(WebApplicationFactory<Program> host, Guid tenantId, TTurn turn,
        CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<TTurn>>().ConsumeAsync(turn, ct);
    }

    internal Task RemoveAsync(WebApplicationFactory<Program> host, QueuedTurn turn, CancellationToken ct) =>
        DispatchTestEvents.TakeAsync(host.Services, Identity, turn.EnvelopeId, ct);

    internal sealed record QueuedTurn(Guid EnvelopeId, bool Scheduled, DateTimeOffset? ExecutionTime, Guid? TenantId, Guid? TurnId, int Lane = 0);
}
