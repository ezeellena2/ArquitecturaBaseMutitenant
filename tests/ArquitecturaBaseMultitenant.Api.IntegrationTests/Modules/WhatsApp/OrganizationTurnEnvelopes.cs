using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los turnos de una organización encolados en una cola de WhatsApp (ADR 0080), leídos del sobre: en las pruebas la cola no se
/// consume sola, así que cada prueba corre el turno encolado con su id, como lo haría la cola, y con él su marca de turno
/// vigente. <paramref name="Queue"/> es la cola y <paramref name="Identity"/>, el mensaje del turno.
/// </summary>
internal sealed record OrganizationTurnEnvelopes(string Queue, string Identity)
{
    /// <summary>Los turnos encolados de la organización, inmediatos y agendados (en la cola o en los sobres de entrada).</summary>
    internal async Task<IReadOnlyList<QueuedTurn>> QueuedAsync(WebApplicationFactory<Program> host, Guid? tenantId, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        // El sobre es binario; el mensaje adentro es JSON (escapado en el agendado), con la organización y el turno como texto.
        // La cola sale de una constante de la prueba, nunca de un dato de afuera; el mensaje va como parámetro.
        var sql = """
            SELECT queued.id AS "EnvelopeId", queued.scheduled AS "Scheduled", queued.execution_time AS "ExecutionTime",
                substring(encode(queued.body, 'escape') from '[Tt]enant[Ii]d\W{{1,12}}([0-9a-fA-F-]{{36}})') AS "Tenant",
                substring(encode(queued.body, 'escape') from '[Tt]urn[Ii]d\W{{1,12}}([0-9a-fA-F-]{{36}})') AS "Turn",
                substring(encode(queued.body, 'escape') from '"[Ll]ane\W{{1,12}}([0-9]+)') AS "Lane"
            FROM (SELECT id, body, false AS scheduled, NULL::timestamptz AS execution_time FROM messaging.wolverine_queue_QUEUE WHERE message_type = {0}
                  UNION ALL
                  SELECT id, body, true, execution_time FROM messaging.wolverine_queue_QUEUE_scheduled WHERE message_type = {0}
                  UNION ALL
                  SELECT id, body, true, execution_time FROM messaging.wolverine_incoming_envelopes
                  WHERE message_type = {0} AND status = 'Scheduled')
                AS queued
            """.Replace("QUEUE", Queue, StringComparison.Ordinal);
        var rows = await Db(scope.ServiceProvider).Database
            .SqlQuery<QueuedTurnRow>(FormattableStringFactory.Create(sql, Identity)).ToListAsync(ct);
        Assert.All(rows, row => Assert.True(Parse(row.Tenant) is not null && Parse(row.Turn) is not null,
            $"A queued {Identity} turn could not be read (scheduled: {row.Scheduled})."));
        return
        [
            .. rows.Select(row => new QueuedTurn(row.EnvelopeId, row.Scheduled, row.ExecutionTime, Parse(row.Tenant), Parse(row.Turn),
                    int.TryParse(row.Lane, System.Globalization.CultureInfo.InvariantCulture, out var lane) ? lane : 0))
                .Where(turn => turn.TenantId == tenantId),
        ];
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

    internal async Task RemoveAsync(WebApplicationFactory<Program> host, QueuedTurn turn, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope.ServiceProvider);
        // La cola sale de una constante de la prueba.
        if (turn.Scheduled)
        {
            // Un agendado local espera en los sobres de entrada; uno de la cola PostgreSQL, en su tabla de agendados.
            await db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                "DELETE FROM messaging.wolverine_queue_" + Queue + "_scheduled WHERE id = {0};", turn.EnvelopeId), ct);
            await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_incoming_envelopes WHERE id = {turn.EnvelopeId};", ct);
        }
        else
            await db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                "DELETE FROM messaging.wolverine_queue_" + Queue + " WHERE id = {0};", turn.EnvelopeId), ct);
    }

    private static Guid? Parse(string? value) => Guid.TryParse(value, out var parsed) ? parsed : null;

    private static ApplicationDbContext Db(IServiceProvider sp) => sp.GetRequiredService<ApplicationDbContext>();

    internal sealed record QueuedTurn(Guid EnvelopeId, bool Scheduled, DateTimeOffset? ExecutionTime, Guid? TenantId, Guid? TurnId, int Lane = 0);

#pragma warning disable CA1812 // Lo materializa EF.
    private sealed record QueuedTurnRow(Guid EnvelopeId, bool Scheduled, DateTimeOffset? ExecutionTime, string? Tenant, string? Turn, string? Lane);
#pragma warning restore CA1812
}
