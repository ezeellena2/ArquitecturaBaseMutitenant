using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Los turnos de las acciones de Formularios en la cola <c>forms</c> (ADR 0080, KAN-700). En las pruebas la cola no se consume
/// sola: cada prueba procesa una ejecución como lo haría un tramo del turno, o corre el turno encolado con su id.
/// </summary>
internal static class FormActionTurns
{
    internal const string Identity = "forms.execute-action";

    /// <summary>Procesa la ejecución como un ítem del turno, en el alcance ya abierto de <paramref name="services"/>.</summary>
    internal static async Task<Result> ProcessAsync(IServiceProvider services, Guid executionId, CancellationToken ct,
        Guid? turnTenantId = null)
    {
        var turn = new ExecuteFormAction(turnTenantId ?? services.GetRequiredService<ITenantContext>().TenantId, Guid.NewGuid());
        await services.GetRequiredService<IOrganizationTurnWork<ExecuteFormAction>>()
            .ProcessAsync(turn, new OrganizationTurnItem(executionId, 0), ct);
        return Result.Success();
    }

    /// <summary>
    /// La ejecución agota sus reintentos en el turno: una pendiente o una frenada, con la última falla; una consulta en duda,
    /// después de cada una de sus esperas, que se anotan en la fila.
    /// </summary>
    internal static async Task GiveUpAsync(IServiceProvider services, Guid executionId, CancellationToken ct)
    {
        var work = services.GetRequiredService<IOrganizationTurnWork<ExecuteFormAction>>();
        var turn = new ExecuteFormAction(services.GetRequiredService<ITenantContext>().TenantId, Guid.NewGuid());
        var db = services.GetRequiredService<ApplicationDbContext>();
        var waits = 0;
        while (true)
        {
            var row = await db.Set<FormActionExecution>().AsNoTracking().SingleAsync(action => action.Id == executionId, ct);
            if (row.State != FormActionExecutionState.InProgress || row.Attempts >= ReconciliationWaits)
            {
                await work.RecordRetryAsync(turn, new OrganizationTurnItem(executionId, row.Attempts), null, ct);
                return;
            }
            await work.RecordRetryAsync(turn, new OrganizationTurnItem(executionId, row.Attempts), null, ct);
            var after = await db.Set<FormActionExecution>().AsNoTracking().SingleAsync(action => action.Id == executionId, ct);
            Assert.Equal(row.Attempts + 1, after.Attempts);
            Assert.NotNull(after.NextAttemptAtUtc);
            Assert.True(++waits <= ReconciliationWaits);
        }
    }

    /// <summary>Las esperas de una consulta en duda antes de quedar «En duda».</summary>
    private const int ReconciliationWaits = 7;

    /// <summary>Los turnos encolados de la organización, inmediatos y agendados: el id de su sobre y el del turno.</summary>
    internal static async Task<IReadOnlyList<QueuedTurn>> QueuedAsync(WebApplicationFactory<Program> host, Guid? tenantId,
        CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var rows = await Db(scope.ServiceProvider).Database.SqlQuery<QueuedTurnRow>($$"""
            SELECT queued.id AS "EnvelopeId", queued.scheduled AS "Scheduled",
                substring(encode(queued.body, 'escape') from '[Tt]enant[Ii]d\W{1,12}([0-9a-fA-F-]{36})') AS "Tenant",
                substring(encode(queued.body, 'escape') from '[Tt]urn[Ii]d\W{1,12}([0-9a-fA-F-]{36})') AS "Turn"
            FROM (SELECT id, body, false AS scheduled FROM messaging.wolverine_queue_forms WHERE message_type = {{Identity}}
                  UNION ALL
                  SELECT id, body, true AS scheduled FROM messaging.wolverine_queue_forms_scheduled WHERE message_type = {{Identity}}
                  UNION ALL
                  SELECT id, body, true AS scheduled FROM messaging.wolverine_incoming_envelopes
                  WHERE message_type = {{Identity}} AND status = 'Scheduled')
                AS queued
            """).ToListAsync(ct);
        Assert.All(rows, row => Assert.True(Parse(row.Tenant) is not null && Parse(row.Turn) is not null,
            $"A queued form action turn could not be read (scheduled: {row.Scheduled})."));
        return
        [
            .. rows.Select(row => new QueuedTurn(row.EnvelopeId, row.Scheduled, Parse(row.Tenant), Parse(row.Turn)))
                .Where(turn => turn.TenantId == tenantId),
        ];
    }

    /// <summary>Corre el turno encolado de la organización como la cola: lo saca y lo consume con su id.</summary>
    internal static async Task<Result> RunQueuedAsync(WebApplicationFactory<Program> host, Guid tenantId, CancellationToken ct)
    {
        var queued = await QueuedAsync(host, tenantId, ct);
        var turn = Assert.Single(queued);
        await RemoveAsync(host, turn, ct);
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<ExecuteFormAction>>()
            .ConsumeAsync(new ExecuteFormAction(tenantId, turn.TurnId), ct);
    }

    /// <summary>Saca de la cola los turnos de la organización y suelta sus marcas, como si se hubieran perdido y vencido.</summary>
    internal static async Task LoseAsync(WebApplicationFactory<Program> host, Guid tenantId, CancellationToken ct)
    {
        foreach (var turn in await QueuedAsync(host, tenantId, ct))
        {
            await RemoveAsync(host, turn, ct);
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>()
                .ReleaseAsync(new ExecuteFormAction(tenantId, turn.TurnId), ct);
        }
    }

    private static async Task RemoveAsync(WebApplicationFactory<Program> host, QueuedTurn turn, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope.ServiceProvider);
        if (turn.Scheduled)
        {
            await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_forms_scheduled WHERE id = {turn.EnvelopeId};", ct);
            await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_incoming_envelopes WHERE id = {turn.EnvelopeId};", ct);
        }
        else
            await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_forms WHERE id = {turn.EnvelopeId};", ct);
    }

    private static Guid? Parse(string? value) => Guid.TryParse(value, out var parsed) ? parsed : null;

    private static ApplicationDbContext Db(IServiceProvider sp) => sp.GetRequiredService<ApplicationDbContext>();

    internal sealed record QueuedTurn(Guid EnvelopeId, bool Scheduled, Guid? TenantId, Guid? TurnId);

#pragma warning disable CA1812 // Lo materializa EF.
    private sealed record QueuedTurnRow(Guid EnvelopeId, bool Scheduled, string? Tenant, string? Turn);
#pragma warning restore CA1812
}
