using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Los turnos de descarga de los archivos del chat en la cola <c>whatsapp</c> (ADR 0080), leídos del sobre: en las pruebas
/// la cola no se consume sola, así que cada prueba corre el turno encolado con su id, como lo haría la cola, y con él su
/// marca de turno vigente.
/// </summary>
internal static class ChatMediaTurns
{
    internal const string Identity = "whatsapp.download-chat-media";

    /// <summary>Los turnos encolados de la organización, inmediatos y agendados (en la cola o en los sobres de entrada): el id de su sobre y el del turno.</summary>
    internal static async Task<IReadOnlyList<QueuedTurn>> QueuedAsync(WebApplicationFactory<Program> host, Guid? tenantId,
        CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        // El sobre es binario; el mensaje adentro es JSON (escapado en el agendado), con la organización y el turno como texto.
        var rows = await Db(scope.ServiceProvider).Database.SqlQuery<QueuedTurnRow>($$"""
            SELECT queued.id AS "EnvelopeId", queued.scheduled AS "Scheduled",
                substring(encode(queued.body, 'escape') from '[Tt]enant[Ii]d\W{1,12}([0-9a-fA-F-]{36})') AS "Tenant",
                substring(encode(queued.body, 'escape') from '[Tt]urn[Ii]d\W{1,12}([0-9a-fA-F-]{36})') AS "Turn"
            FROM (SELECT id, body, false AS scheduled FROM messaging.wolverine_queue_whatsapp WHERE message_type = {{Identity}}
                  UNION ALL
                  SELECT id, body, true AS scheduled FROM messaging.wolverine_queue_whatsapp_scheduled WHERE message_type = {{Identity}}
                  UNION ALL
                  SELECT id, body, true AS scheduled FROM messaging.wolverine_incoming_envelopes
                  WHERE message_type = {{Identity}} AND status = 'Scheduled')
                AS queued
            """).ToListAsync(ct);
        Assert.All(rows, row => Assert.True(Parse(row.Tenant) is not null && Parse(row.Turn) is not null,
            $"A queued chat media turn could not be read (scheduled: {row.Scheduled})."));
        return
        [
            .. rows.Select(row => new QueuedTurn(row.EnvelopeId, row.Scheduled, Parse(row.Tenant), Parse(row.Turn)))
                .Where(turn => turn.TenantId == tenantId),
        ];
    }

    /// <summary>
    /// Corre el turno encolado de la organización como la cola: lo saca y lo consume con su id. Si no hay ninguno en la cola,
    /// corre uno nuevo, como el rescate.
    /// </summary>
    internal static async Task<Result> RunQueuedAsync(WebApplicationFactory<Program> host, Guid tenantId, CancellationToken ct)
    {
        var queued = await QueuedAsync(host, tenantId, ct);
        Assert.True(queued.Count <= 1, "An organization has at most one queued chat media turn.");
        var turn = queued.Count == 1 ? queued[0] : null;
        if (turn is not null) await RemoveAsync(host, turn, ct);
        return await RunAsync(host, new DownloadChatMedia(tenantId, turn?.TurnId ?? Guid.NewGuid()), ct);
    }

    /// <summary>Consume <paramref name="turn"/> en el alcance de su organización, sin pasar por la cola.</summary>
    internal static async Task<Result> RunAsync(WebApplicationFactory<Program> host, DownloadChatMedia turn, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(turn.TenantId!.Value);
        return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<DownloadChatMedia>>().ConsumeAsync(turn, ct);
    }

    /// <summary>
    /// Saca de la cola los turnos de la organización y suelta sus marcas, como si se hubieran perdido y sus marcas hubieran
    /// vencido.
    /// </summary>
    internal static async Task LoseAsync(WebApplicationFactory<Program> host, Guid tenantId, CancellationToken ct)
    {
        foreach (var turn in await QueuedAsync(host, tenantId, ct))
        {
            await RemoveAsync(host, turn, ct);
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>()
                .ReleaseAsync(new DownloadChatMedia(tenantId, turn.TurnId), ct);
        }
    }

    private static async Task RemoveAsync(WebApplicationFactory<Program> host, QueuedTurn turn, CancellationToken ct)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = Db(scope.ServiceProvider);
        if (turn.Scheduled)
        {
            // Un agendado local espera en los sobres de entrada; uno de la cola PostgreSQL, en su tabla de agendados.
            await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_whatsapp_scheduled WHERE id = {turn.EnvelopeId};", ct);
            await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_incoming_envelopes WHERE id = {turn.EnvelopeId};", ct);
        }
        else
            await db.Database.ExecuteSqlAsync($"DELETE FROM messaging.wolverine_queue_whatsapp WHERE id = {turn.EnvelopeId};", ct);
    }

    private static Guid? Parse(string? value) => Guid.TryParse(value, out var parsed) ? parsed : null;

    private static ApplicationDbContext Db(IServiceProvider sp) => sp.GetRequiredService<ApplicationDbContext>();

    internal sealed record QueuedTurn(Guid EnvelopeId, bool Scheduled, Guid? TenantId, Guid? TurnId);

#pragma warning disable CA1812 // Lo materializa EF.
    private sealed record QueuedTurnRow(Guid EnvelopeId, bool Scheduled, string? Tenant, string? Turn);
#pragma warning restore CA1812
}
